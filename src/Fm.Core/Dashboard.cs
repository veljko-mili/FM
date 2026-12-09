namespace Fm.Core;

public sealed record DashboardStats(
    int OpenOrders,
    int UrgentOrders,
    int OverdueOrders,
    int OverduePlans,
    int CompletedThisMonth,
    decimal CostThisMonth);

public static class Dashboard
{
    public static DashboardStats Compute(IReadOnlyCollection<WorkOrder> orders, IReadOnlyCollection<MaintenancePlan> plans, DateTime today)
    {
        var open = orders.Where(o => o.IsOpen).ToList();
        var doneThisMonth = orders
            .Where(o => o.Status == WorkOrderStatus.Done && o.CompletedAt is { } c && c.Year == today.Year && c.Month == today.Month)
            .ToList();
        return new DashboardStats(
            OpenOrders: open.Count,
            UrgentOrders: open.Count(o => o.Priority == Priority.Urgent),
            OverdueOrders: open.Count(o => o.IsOverdue(today)),
            OverduePlans: plans.Count(p => p.NextDue(today) < today.Date),
            CompletedThisMonth: doneThisMonth.Count,
            CostThisMonth: doneThisMonth.Sum(o => o.Cost ?? 0m));
    }

    /// <summary>Redosled: otvoreni pre završenih, zakasneli, pa po prioritetu, roku i broju.</summary>
    public static IEnumerable<WorkOrder> Sort(IEnumerable<WorkOrder> orders, DateTime today) => orders
        .OrderBy(o => o.IsOpen ? 0 : 1)
        .ThenBy(o => o.IsOverdue(today) ? 0 : 1)
        .ThenByDescending(o => o.Priority)
        .ThenBy(o => o.DueDate ?? DateTime.MaxValue)
        .ThenByDescending(o => o.Number);

    public static IEnumerable<WorkOrder> UrgentOrOverdue(IEnumerable<WorkOrder> orders, DateTime today) =>
        Sort(orders.Where(o => o.IsOpen && (o.Priority == Priority.Urgent || o.IsOverdue(today))), today);

    public static IEnumerable<MaintenancePlan> DueWithin(IEnumerable<MaintenancePlan> plans, DateTime today, int days) => plans
        .Where(p => p.NextDue(today) <= today.Date.AddDays(days))
        .OrderBy(p => p.NextDue(today));

    /// <summary>Najviši prioritet otvorenog naloga po elementu modela (za bojenje u 3D).</summary>
    public static Dictionary<string, Priority> OpenPriorityByElement(IEnumerable<WorkOrder> orders)
    {
        var map = new Dictionary<string, Priority>(StringComparer.Ordinal);
        foreach (var o in orders)
        {
            if (!o.IsOpen || string.IsNullOrEmpty(o.ElementGuid)) continue;
            if (!map.TryGetValue(o.ElementGuid, out var cur) || o.Priority > cur) map[o.ElementGuid] = o.Priority;
        }
        return map;
    }

    public static bool Matches(WorkOrder o, string? search)
    {
        if (string.IsNullOrWhiteSpace(search)) return true;
        var q = search.Trim();
        return o.Number.ToString().Contains(q)
            || new[] { o.Title, o.Description, o.Location, o.Equipment, o.Assignee, o.Note, o.ElementName }
                .Any(s => s?.Contains(q, StringComparison.CurrentCultureIgnoreCase) == true);
    }
}
