namespace Fm.Ifc;

/// <summary>Srpski nazivi za IFC tipove elemenata.</summary>
public static class Categories
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["IFCWALL"] = "Zidovi", ["IFCWALLSTANDARDCASE"] = "Zidovi", ["IFCCURTAINWALL"] = "Fasade (zid-zavese)",
        ["IFCSLAB"] = "Ploče", ["IFCROOF"] = "Krov", ["IFCDOOR"] = "Vrata", ["IFCWINDOW"] = "Prozori",
        ["IFCCOLUMN"] = "Stubovi", ["IFCBEAM"] = "Grede", ["IFCMEMBER"] = "Profili", ["IFCPLATE"] = "Paneli",
        ["IFCSTAIR"] = "Stepenice", ["IFCSTAIRFLIGHT"] = "Stepenišni krakovi", ["IFCRAMP"] = "Rampe",
        ["IFCRAILING"] = "Ograde", ["IFCCOVERING"] = "Obloge / plafoni", ["IFCFOOTING"] = "Temelji", ["IFCPILE"] = "Šipovi",
        ["IFCFURNISHINGELEMENT"] = "Nameštaj", ["IFCFURNITURE"] = "Nameštaj", ["IFCSPACE"] = "Prostorije",
        ["IFCBUILDINGELEMENTPROXY"] = "Generički elementi", ["IFCSITE"] = "Teren",
        ["IFCFLOWTERMINAL"] = "Terminali instalacija", ["IFCFLOWSEGMENT"] = "Segmenti instalacija",
        ["IFCFLOWFITTING"] = "Fitinzi", ["IFCFLOWCONTROLLER"] = "Ventili / regulatori",
        ["IFCFLOWMOVINGDEVICE"] = "Pumpe / ventilatori", ["IFCENERGYCONVERSIONDEVICE"] = "Uređaji (HVAC)",
        ["IFCDISTRIBUTIONCONTROLELEMENT"] = "Senzori / kontrole",
        ["IFCDUCTSEGMENT"] = "Kanali", ["IFCDUCTFITTING"] = "Fitinzi kanala", ["IFCAIRTERMINAL"] = "Anemostati / rešetke",
        ["IFCPIPESEGMENT"] = "Cevi", ["IFCPIPEFITTING"] = "Fitinzi cevi", ["IFCVALVE"] = "Ventili",
        ["IFCPUMP"] = "Pumpe", ["IFCFAN"] = "Ventilatori", ["IFCSANITARYTERMINAL"] = "Sanitarije",
        ["IFCLIGHTFIXTURE"] = "Rasveta", ["IFCLAMP"] = "Rasveta",
        ["IFCCABLECARRIERSEGMENT"] = "Kablovski regali", ["IFCCABLESEGMENT"] = "Kablovi",
        ["IFCELECTRICAPPLIANCE"] = "Električni uređaji", ["IFCOUTLET"] = "Utičnice", ["IFCSWITCHINGDEVICE"] = "Prekidači",
        ["IFCDISTRIBUTIONBOARD"] = "Razvodni ormani", ["IFCELECTRICDISTRIBUTIONBOARD"] = "Razvodni ormani",
        ["IFCUNITARYEQUIPMENT"] = "HVAC jedinice", ["IFCCHILLER"] = "Čileri", ["IFCBOILER"] = "Kotlovi",
        ["IFCAIRTOAIRHEATRECOVERY"] = "Rekuperatori", ["IFCTRANSPORTELEMENT"] = "Liftovi / transport",
        ["IFCSHADINGDEVICE"] = "Senila",
    };

    public static string Of(string ifcTypeUpper) =>
        Names.TryGetValue(ifcTypeUpper, out var n) ? n
        : ifcTypeUpper.StartsWith("IFC", StringComparison.OrdinalIgnoreCase) && ifcTypeUpper.Length > 3
            ? "Ifc" + char.ToUpperInvariant(ifcTypeUpper[3]) + ifcTypeUpper[4..].ToLowerInvariant()
            : ifcTypeUpper;
}
