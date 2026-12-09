using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using Fm.Core;

namespace Fm.App.ViewModels;

public sealed record Option<T>(T Value, string Text)
{
    public override string ToString() => Text;
}

/// <summary>Red u tabeli naloga (tekstovi za prikaz).</summary>
public sealed class WorkOrderRow
{
    public WorkOrderRow(WorkOrder o, DateTime today)
    {
        Order = o;
        IsOverdue = o.IsOverdue(today);
    }

    public WorkOrder Order { get; }
    public int Number => Order.Number;
    public string Title => Order.Title;
    public string TypeText => Labels.Of(Order.Type);
    public string PriorityText => Labels.Of(Order.Priority);
    public Priority Priority => Order.Priority;
    public string StatusText => Labels.Of(Order.Status);
    public bool IsDone => !Order.IsOpen;
    public bool IsOverdue { get; }
    public string? Location => Order.Location;
    public string? Equipment => Order.Equipment;
    public DateTime? DueDate => Order.DueDate;
    public string? Assignee => Order.Assignee;
    public decimal? Cost => Order.Cost;
    public string ModelText => string.IsNullOrEmpty(Order.ElementGuid) ? "" : "🧊";
}

/// <summary>Red u tabeli preventivnih planova.</summary>
public sealed class PlanRow
{
    public PlanRow(MaintenancePlan p, DateTime today)
    {
        Plan = p;
        NextDue = p.NextDue(today);
        var days = p.DaysUntilDue(today);
        State = days < 0 ? "late" : days <= 7 ? "soon" : "ok";
        WhenText = p.LastDone is null ? "Nikad izvršeno"
            : days < 0 ? $"Kasni {-days} d"
            : days == 0 ? "Danas"
            : $"Za {days} d";
    }

    public MaintenancePlan Plan { get; }
    public string Name => Plan.Name;
    public string? Location => Plan.Location;
    public string? Equipment => Plan.Equipment;
    public int IntervalDays => Plan.IntervalDays;
    public DateTime? LastDone => Plan.LastDone;
    public DateTime NextDue { get; }
    public string WhenText { get; }
    /// <summary>late / soon / ok – za boju reda.</summary>
    public string State { get; }
}

public partial class MainViewModel : ObservableObject
{
    public const string ModelSettingKey = "model_path";

    private List<WorkOrder> _orders = new();
    private List<MaintenancePlan> _plans = new();

    public ProjectDatabase? Db { get; private set; }

    [ObservableProperty] private string _windowTitle = "FM Održavanje";
    [ObservableProperty] private bool _hasProject;
    [ObservableProperty] private DashboardStats _stats = new(0, 0, 0, 0, 0, 0m);
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private Option<int> _statusFilter;

    private const int FilterOpen = -2, FilterAll = -1;

    public ObservableCollection<WorkOrderRow> Orders { get; } = new();
    public ObservableCollection<WorkOrderRow> UrgentOrders { get; } = new();
    public ObservableCollection<PlanRow> Plans { get; } = new();
    public ObservableCollection<PlanRow> DuePlans { get; } = new();

    public IReadOnlyList<Option<int>> StatusFilters { get; } =
        new[] { new Option<int>(FilterOpen, "Otvoreni"), new Option<int>(FilterAll, "Svi") }
        .Concat(Enum.GetValues<WorkOrderStatus>().Select(s => new Option<int>((int)s, Labels.Of(s))))
        .ToList();

    /// <summary>Javlja se posle svake izmene naloga ili planova (npr. da se oboji 3D model).</summary>
    public event Action? DataChanged;

    public MainViewModel()
    {
        _statusFilter = StatusFilters[0];
    }

    public IReadOnlyList<WorkOrder> AllOrders => _orders;
    public static DateTime Today => DateTime.Today;

    partial void OnSearchChanged(string value) => ApplyOrderFilter();
    partial void OnStatusFilterChanged(Option<int> value) => ApplyOrderFilter();

    // ---------- Projekat ----------
    public void OpenProject(string path)
    {
        var db = ProjectDatabase.Open(path);
        Db?.Dispose();
        Db = db;
        HasProject = true;
        WindowTitle = $"{db.ProjectName} – FM Održavanje";
        AppSettings.LastProject = db.FilePath;
        Refresh();
    }

    public void CloseProject()
    {
        Db?.Dispose();
        Db = null;
        HasProject = false;
        WindowTitle = "FM Održavanje";
        _orders.Clear();
        _plans.Clear();
        Refresh();
    }

    /// <summary>Apsolutna putanja IFC modela projekta (čuva se relativno u odnosu na projekat).</summary>
    public string? ModelPath
    {
        get
        {
            var rel = Db?.GetSetting(ModelSettingKey);
            if (Db is null || string.IsNullOrEmpty(rel)) return null;
            return Path.IsPathRooted(rel) ? rel : Path.GetFullPath(Path.Combine(Db.ProjectFolder, rel));
        }
    }

    /// <summary>Kopira IFC u folder projekta (Modeli\) i pamti ga kao model projekta.</summary>
    public string ImportModel(string sourcePath)
    {
        if (Db is null) throw new InvalidOperationException("Nijedan projekat nije otvoren.");
        var folder = Path.Combine(Db.ProjectFolder, "Modeli");
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, Path.GetFileName(sourcePath));
        if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            File.Copy(sourcePath, target, overwrite: true);
        Db.SetSetting(ModelSettingKey, Path.GetRelativePath(Db.ProjectFolder, target));
        return target;
    }

    // ---------- Podaci ----------
    public void Refresh()
    {
        _orders = Db?.GetWorkOrders() ?? new List<WorkOrder>();
        _plans = Db?.GetPlans() ?? new List<MaintenancePlan>();
        var today = Today;

        Stats = Dashboard.Compute(_orders, _plans, today);
        Reset(UrgentOrders, Dashboard.UrgentOrOverdue(_orders, today).Select(o => new WorkOrderRow(o, today)));
        Reset(Plans, _plans.OrderBy(p => p.NextDue(today)).Select(p => new PlanRow(p, today)));
        Reset(DuePlans, Dashboard.DueWithin(_plans, today, 7).Select(p => new PlanRow(p, today)));
        ApplyOrderFilter();
        OnPropertyChanged(nameof(KnownLocations));
        OnPropertyChanged(nameof(KnownEquipment));
        OnPropertyChanged(nameof(KnownAssignees));
        DataChanged?.Invoke();
    }

    private void ApplyOrderFilter()
    {
        var today = Today;
        var f = StatusFilter?.Value ?? FilterOpen;
        var list = _orders.Where(o =>
            (f == FilterOpen ? o.IsOpen : f == FilterAll || (int)o.Status == f) && Dashboard.Matches(o, Search));
        Reset(Orders, Dashboard.Sort(list, today).Select(o => new WorkOrderRow(o, today)));
    }

    private static void Reset<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var i in items) target.Add(i);
    }

    public IReadOnlyList<string> KnownLocations => Distinct(_orders.Select(o => o.Location).Concat(_plans.Select(p => p.Location)));
    public IReadOnlyList<string> KnownEquipment => Distinct(_orders.Select(o => o.Equipment).Concat(_plans.Select(p => p.Equipment)));
    public IReadOnlyList<string> KnownAssignees => Distinct(_orders.Select(o => o.Assignee));

    private static List<string> Distinct(IEnumerable<string?> values) => values
        .Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!.Trim())
        .Distinct(StringComparer.CurrentCultureIgnoreCase)
        .OrderBy(v => v, StringComparer.CurrentCulture)
        .ToList();

    public IEnumerable<WorkOrder> OrdersForElement(string guid) =>
        Dashboard.Sort(_orders.Where(o => o.ElementGuid == guid), Today);

    public void SaveOrder(WorkOrder o) { Db!.SaveWorkOrder(o); Refresh(); }
    public void DeleteOrder(WorkOrder o) { Db!.DeleteWorkOrder(o.Id); Refresh(); }
    public void SavePlan(MaintenancePlan p) { Db!.SavePlan(p); Refresh(); }
    public void DeletePlan(MaintenancePlan p) { Db!.DeletePlan(p.Id); Refresh(); }

    public void MarkPlanDone(MaintenancePlan p)
    {
        p.LastDone = Today;
        SavePlan(p);
    }

    /// <summary>Novi nalog popunjen iz preventivnog plana.</summary>
    public static WorkOrder OrderFromPlan(MaintenancePlan p)
    {
        var due = p.NextDue(Today);
        return new WorkOrder
        {
            Title = p.Name,
            Type = WorkOrderType.Preventive,
            Location = p.Location,
            Equipment = p.Equipment,
            Description = p.Note,
            DueDate = due < Today ? Today : due,
            ElementGuid = p.ElementGuid,
            ElementName = p.ElementName,
        };
    }

    /// <summary>Izvoz svih naloga u CSV (otvara se u Excel-u).</summary>
    public void ExportOrdersCsv(string path)
    {
        static string Q(object? v)
        {
            var s = v switch
            {
                null => "",
                DateTime d => d.ToString("dd.MM.yyyy"),
                _ => v.ToString() ?? "",
            };
            return s.IndexOfAny(new[] { ';', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        var sb = new StringBuilder();
        sb.AppendLine("Broj;Naslov;Tip;Prioritet;Status;Lokacija;Oprema;Opis;Rok;Izvršilac;Trošak (RSD);Kreirano;Završeno;Element modela;GlobalId;Napomena");
        foreach (var o in _orders.OrderBy(o => o.Number))
        {
            sb.AppendLine(string.Join(";", new object?[]
            {
                o.Number, o.Title, Labels.Of(o.Type), Labels.Of(o.Priority), Labels.Of(o.Status), o.Location, o.Equipment,
                o.Description, o.DueDate, o.Assignee, o.Cost, o.CreatedAt, o.CompletedAt, o.ElementName, o.ElementGuid, o.Note,
            }.Select(Q)));
        }
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }
}

/// <summary>Podešavanja programa (poslednji otvoreni projekat).</summary>
public static class AppSettings
{
    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FmOdrzavanje");
    private static string LastProjectFile => Path.Combine(Folder, "last-project.txt");

    public static string? LastProject
    {
        get
        {
            try { return File.Exists(LastProjectFile) ? File.ReadAllText(LastProjectFile).Trim() : null; }
            catch (IOException) { return null; }
        }
        set
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(LastProjectFile, value ?? "");
            }
            catch (IOException) { /* nije bitno */ }
        }
    }
}
