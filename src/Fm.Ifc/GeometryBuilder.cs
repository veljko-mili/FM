using Xbim.Common.Geometry;
using Xbim.Common.XbimExtensions;
using Xbim.Ifc;
using Xbim.Ifc4.Interfaces;
using Xbim.ModelGeometry.Scene;

namespace Fm.Ifc;

/// <summary>Trouglovi jednog elementa u jednoj boji. Koordinate su u metrima, Z je gore, centrirano na model.</summary>
public sealed class ElementMesh
{
    public required int Label { get; init; }
    public required string IfcType { get; init; }
    public required float R { get; init; }
    public required float G { get; init; }
    public required float B { get; init; }
    public required float A { get; init; }
    public required float[] Positions { get; init; }  // x,y,z,...
    public required float[] Normals { get; init; }    // x,y,z,...
    public required int[] Indices { get; init; }
    public int TriangleCount => Indices.Length / 3;
}

public sealed class ModelGeometry
{
    public required IReadOnlyList<ElementMesh> Meshes { get; init; }
    /// <summary>Pomeraj (u metrima) koji je oduzet od koordinata da bi model bio oko nule.</summary>
    public required (double X, double Y, double Z) Offset { get; init; }
}

/// <summary>
/// Pravi 3D geometriju iz IFC modela pomoću xBIM geometrijskog motora.
/// Napomena: motor je nativna Windows biblioteka – radi samo na Windows-u.
/// </summary>
public static class GeometryBuilder
{
    private static readonly HashSet<string> SkipTypes = new(StringComparer.OrdinalIgnoreCase) { "IFCOPENINGELEMENT" };

    public static ModelGeometry Build(IfcModel model, Action<int>? progress = null, CancellationToken ct = default)
    {
        var store = model.Store;
        var ctx = new Xbim3DModelContext(store);
        ctx.CreateContext((p, _) => progress?.Invoke(Math.Clamp(p, 0, 100) * 8 / 10), true);

        double toMeters = 1.0 / store.ModelFactors.OneMeter;
        var colourMap = new XbimColourMap(StandardColourMaps.IfcProductTypeMap);
        var styleColours = new Dictionary<int, XbimColour>();
        var shapes = new Dictionary<int, XbimShapeTriangulation?>();
        var pieces = new List<(int Label, string Type, XbimColour Colour, XbimShapeTriangulation Tri)>();

        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;

        var instances = ctx.ShapeInstances()
            .Where(i => i.RepresentationType == XbimGeometryRepresentationType.OpeningsAndAdditionsIncluded)
            .ToList();

        for (int n = 0; n < instances.Count; n++)
        {
            ct.ThrowIfCancellationRequested();
            var inst = instances[n];
            var type = store.Metadata.ExpressType(inst.IfcTypeId);
            if (type is null || SkipTypes.Contains(type.ExpressNameUpper)) continue;

            if (!shapes.TryGetValue(inst.ShapeGeometryLabel, out var local))
            {
                local = ReadShape(ctx, inst.ShapeGeometryLabel);
                shapes[inst.ShapeGeometryLabel] = local;
            }
            if (local is null) continue;

            var tri = local.Transform(inst.Transformation);
            foreach (var v in tri.Vertices)
            {
                minX = Math.Min(minX, v.X); minY = Math.Min(minY, v.Y); minZ = Math.Min(minZ, v.Z);
                maxX = Math.Max(maxX, v.X); maxY = Math.Max(maxY, v.Y); maxZ = Math.Max(maxZ, v.Z);
            }
            pieces.Add((inst.IfcProductLabel, type.ExpressNameUpper, ColourOf(store, inst, type.Name, colourMap, styleColours), tri));

            if (n % 200 == 0) progress?.Invoke(80 + n * 15 / Math.Max(1, instances.Count));
        }

        if (pieces.Count == 0)
            return new ModelGeometry { Meshes = Array.Empty<ElementMesh>(), Offset = (0, 0, 0) };

        // Centar u dvostrukoj preciznosti – Revit koordinate mogu biti ogromne (geodetske), pa ih pomeramo pre prelaska na float.
        double cx = (minX + maxX) / 2, cy = (minY + maxY) / 2, cz = minZ;

        var meshes = pieces
            .GroupBy(p => (p.Label, ColourKey(p.Colour)))
            .Select(g => ToMesh(g.Key.Label, g.First().Type, g.First().Colour, g.Select(p => p.Tri), cx, cy, cz, toMeters))
            .Where(m => m.Indices.Length > 0)
            .ToList();

        progress?.Invoke(100);
        return new ModelGeometry { Meshes = meshes, Offset = (cx * toMeters, cy * toMeters, cz * toMeters) };
    }

    private static XbimShapeTriangulation? ReadShape(Xbim3DModelContext ctx, int shapeLabel)
    {
        var geom = ctx.ShapeGeometry(shapeLabel);
        if (geom is null || geom.Format != XbimGeometryType.PolyhedronBinary) return null;
        var data = ((IXbimShapeGeometryData)geom).ShapeData;
        if (data is null || data.Length == 0) return null;
        using var br = new BinaryReader(new MemoryStream(data));
        var tri = br.ReadShapeTriangulation();
        // xBIM v6 može da čuva oblik relativno u odnosu na lokalni pomeraj
        if (geom.LocalShapeDisplacement is { } d)
            tri = tri.Transform(XbimMatrix3D.CreateTranslation(d.X, d.Y, d.Z));
        return tri;
    }

    private static XbimColour ColourOf(IfcStore store, XbimShapeInstance inst, string typeName, XbimColourMap map, Dictionary<int, XbimColour> cache)
    {
        if (inst.HasStyle && inst.StyleLabel > 0)
        {
            if (!cache.TryGetValue(inst.StyleLabel, out var c))
            {
                c = store.Instances[inst.StyleLabel] is IIfcSurfaceStyle style ? new XbimColour(style) : map[typeName];
                cache[inst.StyleLabel] = c;
            }
            return c;
        }
        return map[typeName];
    }

    private static (int, int, int, int) ColourKey(XbimColour c) =>
        ((int)(c.Red * 255), (int)(c.Green * 255), (int)(c.Blue * 255), (int)(c.Alpha * 255));

    private static ElementMesh ToMesh(int label, string type, XbimColour colour, IEnumerable<XbimShapeTriangulation> tris,
        double cx, double cy, double cz, double scale)
    {
        var pos = new List<float>();
        var nor = new List<float>();
        var idx = new List<int>();
        var faceMap = new Dictionary<int, int>();

        foreach (var tri in tris)
        {
            var verts = tri.Vertices;
            foreach (var face in tri.Faces)
            {
                var indices = face.Indices;
                var normals = face.Normals;
                bool planar = normals.Count == 1 || face.IsPlanar;
                faceMap.Clear();
                for (int k = 0; k < indices.Count; k++)
                {
                    int vi = indices[k];
                    if (planar && faceMap.TryGetValue(vi, out var existing))
                    {
                        idx.Add(existing);
                        continue;
                    }
                    var p = verts[vi];
                    var nv = normals.Count == 0 ? new XbimVector3D(0, 0, 1)
                        : (planar ? normals[0] : normals[Math.Min(k, normals.Count - 1)]).Normal;
                    int newIndex = pos.Count / 3;
                    pos.Add((float)((p.X - cx) * scale));
                    pos.Add((float)((p.Y - cy) * scale));
                    pos.Add((float)((p.Z - cz) * scale));
                    nor.Add((float)nv.X); nor.Add((float)nv.Y); nor.Add((float)nv.Z);
                    idx.Add(newIndex);
                    if (planar) faceMap[vi] = newIndex;
                }
            }
        }

        return new ElementMesh
        {
            Label = label,
            IfcType = type,
            R = colour.Red, G = colour.Green, B = colour.Blue,
            A = colour.Alpha <= 0 ? 1f : colour.Alpha,
            Positions = pos.ToArray(),
            Normals = nor.ToArray(),
            Indices = idx.ToArray(),
        };
    }
}
