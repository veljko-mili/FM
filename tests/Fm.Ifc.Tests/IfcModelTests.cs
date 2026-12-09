using Fm.Ifc;

/// <summary>
/// Testovi koriste javni uzorak AC20-FZK-Haus.ifc (KIT). Fajl se ne čuva u repou:
/// CI ga preuzima u tests/data, a lokalno ga možeš staviti tamo ručno. Bez fajla se testovi preskaču.
/// </summary>
public class IfcModelTests
{
    internal static string? SamplePath()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            var p = Path.Combine(dir, "tests", "data", "AC20-FZK-Haus.ifc");
            if (File.Exists(p)) return p;
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    [SkippableFact]
    public void Builds_storey_tree_with_categories_and_properties()
    {
        var path = SamplePath();
        Skip.If(path is null, "Nema uzorka tests/data/AC20-FZK-Haus.ifc");

        using var model = IfcModel.Open(path!);
        Assert.Equal(new[] { "Erdgeschoss", "Dachgeschoss" }, model.Tree.Where(s => s.Name != "Bez sprata").Select(s => s.Name));

        var ground = model.Tree[0];
        var walls = ground.Categories.Single(c => c.Name == "Zidovi");
        Assert.True(walls.Elements.Count > 0);
        Assert.All(walls.Elements, e => Assert.Equal("Erdgeschoss", e.Storey));
        Assert.DoesNotContain(model.Elements.Values, e => e.IfcType == "IFCOPENINGELEMENT");

        var wall = walls.Elements[0];
        Assert.Same(wall, model.ByGlobalId[wall.GlobalId]);
        var props = model.GetProperties(wall.Label);
        Assert.Contains(props, g => g.Name == "Pset_WallCommon");
        Assert.All(props, g => Assert.NotEmpty(g.Properties));
    }

    [Fact]
    public void Category_names_fall_back_to_readable_ifc_name()
    {
        Assert.Equal("Zidovi", Categories.Of("IFCWALLSTANDARDCASE"));
        Assert.Equal("IfcTendon", Categories.Of("IFCTENDON"));
    }
}

public class GeometryTests
{
    [SkippableFact]
    public void Builds_meshes_on_windows()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "xBIM geometrijski motor radi samo na Windows-u");
        var path = IfcModelTests.SamplePath();
        Skip.If(path is null, "Nema uzorka tests/data/AC20-FZK-Haus.ifc");

        using var model = IfcModel.Open(path!);
        var geo = GeometryBuilder.Build(model);
        Assert.True(geo.Meshes.Count > 50, $"Premalo mesh-eva: {geo.Meshes.Count}");
        Assert.All(geo.Meshes, m =>
        {
            Assert.Equal(m.Positions.Length, m.Normals.Length);
            Assert.Equal(0, m.Indices.Length % 3);
            Assert.True(m.Indices.Max() < m.Positions.Length / 3);
        });
        // Kuća je ~12 x 10 m: sve koordinate treba da budu u metrima, blizu nule
        var maxAbs = geo.Meshes.SelectMany(m => m.Positions).Max(Math.Abs);
        Assert.InRange(maxAbs, 5, 100);
        Assert.Contains(geo.Meshes, m => model.Elements.ContainsKey(m.Label));
    }
}
