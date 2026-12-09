using Fm.Core;

public sealed class ProjectDatabaseTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"fm-test-{Guid.NewGuid():N}.fmdb");
    private static readonly DateTime Today = new(2026, 12, 9);

    public void Dispose()
    {
        foreach (var f in new[] { _path, _path + "-wal", _path + "-shm" })
            if (File.Exists(f)) File.Delete(f);
    }

    [Fact]
    public void New_orders_get_sequential_numbers_and_round_trip()
    {
        using (var db = ProjectDatabase.Open(_path))
        {
            var a = db.SaveWorkOrder(new WorkOrder
            {
                Title = "  Curi voda  ", Priority = Priority.Urgent, DueDate = Today.AddDays(-2),
                Cost = 1234.56m, Location = "Zgrada A", ElementGuid = "3tCgZT92j6fw8fXgwCL3Jm", ElementName = "Zid",
            }, Today);
            var b = db.SaveWorkOrder(new WorkOrder { Title = "Sijalica" }, Today);
            Assert.Equal(1, a.Number);
            Assert.Equal(2, b.Number);
            Assert.Equal("Curi voda", a.Title);
        }

        using (var db = ProjectDatabase.Open(_path))
        {
            var all = db.GetWorkOrders();
            Assert.Equal(2, all.Count);
            var a = all[0];
            Assert.Equal(Priority.Urgent, a.Priority);
            Assert.Equal(Today.AddDays(-2), a.DueDate);
            Assert.Equal(1234.56m, a.Cost);
            Assert.Equal(Today, a.CreatedAt);
            Assert.Equal("3tCgZT92j6fw8fXgwCL3Jm", a.ElementGuid);
            Assert.Null(all[1].DueDate);
            Assert.Null(all[1].Cost);
        }
    }

    [Fact]
    public void Completion_date_follows_status()
    {
        using var db = ProjectDatabase.Open(_path);
        var o = db.SaveWorkOrder(new WorkOrder { Title = "Klima" }, Today);
        Assert.Null(o.CompletedAt);

        o.Status = WorkOrderStatus.Done;
        db.SaveWorkOrder(o, Today);
        Assert.Equal(Today, db.GetWorkOrder(o.Id)!.CompletedAt);

        o.Status = WorkOrderStatus.InProgress;
        db.SaveWorkOrder(o, Today);
        Assert.Null(db.GetWorkOrder(o.Id)!.CompletedAt);
    }

    [Fact]
    public void Empty_title_is_rejected()
    {
        using var db = ProjectDatabase.Open(_path);
        Assert.Throws<ArgumentException>(() => db.SaveWorkOrder(new WorkOrder { Title = "   " }));
    }

    [Fact]
    public void Plans_and_settings_round_trip()
    {
        using var db = ProjectDatabase.Open(_path);
        var p = db.SavePlan(new MaintenancePlan { Name = "Filter K1", IntervalDays = 90, LastDone = Today.AddDays(-100) });
        db.SetSetting("model", "kuca.ifc");

        var loaded = Assert.Single(db.GetPlans());
        Assert.Equal(Today.AddDays(-10), loaded.NextDue(Today));
        Assert.Equal("kuca.ifc", db.GetSetting("model"));

        db.DeletePlan(p.Id);
        db.SetSetting("model", null);
        Assert.Empty(db.GetPlans());
        Assert.Null(db.GetSetting("model"));
    }
}
