using Fm.Core;

public class DashboardTests
{
    private static readonly DateTime Today = new(2026, 12, 9);

    [Fact]
    public void Stats_count_open_urgent_overdue_and_monthly_cost()
    {
        var orders = new List<WorkOrder>
        {
            new() { Number = 1, Title = "a", Priority = Priority.Urgent },
            new() { Number = 2, Title = "b", DueDate = Today.AddDays(-1) },
            new() { Number = 3, Title = "c", Status = WorkOrderStatus.Done, CompletedAt = Today, Cost = 100m },
            new() { Number = 4, Title = "d", Status = WorkOrderStatus.Done, CompletedAt = Today.AddMonths(-1), Cost = 999m },
        };
        var plans = new List<MaintenancePlan>
        {
            new() { Name = "late", IntervalDays = 10, LastDone = Today.AddDays(-11) },
            new() { Name = "never", IntervalDays = 10 },
            new() { Name = "ok", IntervalDays = 10, LastDone = Today },
        };

        var s = Dashboard.Compute(orders, plans, Today);
        Assert.Equal(new DashboardStats(2, 1, 1, 1, 1, 100m), s);
    }

    [Fact]
    public void Sort_puts_overdue_and_urgent_first()
    {
        var orders = new[]
        {
            new WorkOrder { Number = 1, Title = "done", Status = WorkOrderStatus.Done, Priority = Priority.Urgent },
            new WorkOrder { Number = 2, Title = "low" , Priority = Priority.Low },
            new WorkOrder { Number = 3, Title = "urgent", Priority = Priority.Urgent },
            new WorkOrder { Number = 4, Title = "late", Priority = Priority.Low, DueDate = Today.AddDays(-3) },
        };
        Assert.Equal(new[] { 4, 3, 2, 1 }, Dashboard.Sort(orders, Today).Select(o => o.Number));
    }

    [Fact]
    public void Element_priority_uses_highest_open_order()
    {
        var orders = new[]
        {
            new WorkOrder { Title = "x", ElementGuid = "G1", Priority = Priority.Low },
            new WorkOrder { Title = "y", ElementGuid = "G1", Priority = Priority.High },
            new WorkOrder { Title = "z", ElementGuid = "G2", Priority = Priority.Urgent, Status = WorkOrderStatus.Done },
        };
        var map = Dashboard.OpenPriorityByElement(orders);
        Assert.Equal(Priority.High, map["G1"]);
        Assert.False(map.ContainsKey("G2"));
    }

    [Fact]
    public void Search_matches_number_and_text_case_insensitive()
    {
        var o = new WorkOrder { Number = 17, Title = "Curi voda", Location = "Zgrada A" };
        Assert.True(Dashboard.Matches(o, "17"));
        Assert.True(Dashboard.Matches(o, "zgrada"));
        Assert.False(Dashboard.Matches(o, "lift"));
    }
}
