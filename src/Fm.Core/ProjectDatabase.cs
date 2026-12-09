using System.Globalization;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Fm.Core;

/// <summary>
/// Projekat je jedan SQLite fajl (.fmdb) sa nalozima, preventivnim planovima i podešavanjima.
/// </summary>
public sealed class ProjectDatabase : IDisposable
{
    public const string FileExtension = ".fmdb";
    private const int SchemaVersion = 1;

    private readonly SqliteConnection _conn;
    public string FilePath { get; }

    static ProjectDatabase()
    {
        SqlMapper.AddTypeHandler(new DateTimeHandler());
        SqlMapper.AddTypeHandler(new NullableDateTimeHandler());
        SqlMapper.AddTypeHandler(new DecimalHandler());
    }

    private ProjectDatabase(string path)
    {
        FilePath = Path.GetFullPath(path);
        _conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = FilePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString());
        _conn.Open();
        _conn.Execute("PRAGMA foreign_keys = ON; PRAGMA journal_mode = WAL;");
        Migrate();
    }

    /// <summary>Otvara postojeći ili pravi novi projekat.</summary>
    public static ProjectDatabase Open(string path) => new(path);

    public string ProjectName => Path.GetFileNameWithoutExtension(FilePath);
    public string ProjectFolder => Path.GetDirectoryName(FilePath)!;

    private void Migrate()
    {
        var version = _conn.ExecuteScalar<long>("PRAGMA user_version");
        if (version >= SchemaVersion) return;

        using var tx = _conn.BeginTransaction();
        _conn.Execute("""
            CREATE TABLE IF NOT EXISTS settings (
                key   TEXT PRIMARY KEY,
                value TEXT
            );
            CREATE TABLE IF NOT EXISTS work_orders (
                Id           INTEGER PRIMARY KEY AUTOINCREMENT,
                Number       INTEGER NOT NULL UNIQUE,
                Title        TEXT NOT NULL,
                Type         INTEGER NOT NULL,
                Priority     INTEGER NOT NULL,
                Status       INTEGER NOT NULL,
                Location     TEXT,
                Equipment    TEXT,
                Description  TEXT,
                Assignee     TEXT,
                Note         TEXT,
                DueDate      TEXT,
                Cost         TEXT,
                CreatedAt    TEXT NOT NULL,
                CompletedAt  TEXT,
                ElementGuid  TEXT,
                ElementName  TEXT
            );
            CREATE INDEX IF NOT EXISTS ix_work_orders_element ON work_orders(ElementGuid);
            CREATE TABLE IF NOT EXISTS maintenance_plans (
                Id           INTEGER PRIMARY KEY AUTOINCREMENT,
                Name         TEXT NOT NULL,
                Location     TEXT,
                Equipment    TEXT,
                IntervalDays INTEGER NOT NULL,
                LastDone     TEXT,
                Note         TEXT,
                ElementGuid  TEXT,
                ElementName  TEXT
            );
            """, transaction: tx);
        _conn.Execute($"PRAGMA user_version = {SchemaVersion}", transaction: tx);
        tx.Commit();
    }

    // ---------- Podešavanja ----------
    public string? GetSetting(string key) =>
        _conn.ExecuteScalar<string?>("SELECT value FROM settings WHERE key = @key", new { key });

    public void SetSetting(string key, string? value)
    {
        if (value is null)
            _conn.Execute("DELETE FROM settings WHERE key = @key", new { key });
        else
            _conn.Execute("INSERT INTO settings(key, value) VALUES(@key, @value) ON CONFLICT(key) DO UPDATE SET value = excluded.value", new { key, value });
    }

    // ---------- Radni nalozi ----------
    public List<WorkOrder> GetWorkOrders() =>
        _conn.Query<WorkOrder>("SELECT * FROM work_orders ORDER BY Number").ToList();

    public WorkOrder? GetWorkOrder(long id) =>
        _conn.QuerySingleOrDefault<WorkOrder>("SELECT * FROM work_orders WHERE Id = @id", new { id });

    /// <summary>Čuva nalog: novi dobija sledeći broj, a datum završetka se postavlja/briše prema statusu.</summary>
    public WorkOrder SaveWorkOrder(WorkOrder order, DateTime? today = null)
    {
        var day = (today ?? DateTime.Today).Date;
        order.Title = order.Title.Trim();
        if (order.Title.Length == 0) throw new ArgumentException("Naslov naloga je obavezan.");

        if (order.Status == WorkOrderStatus.Done) order.CompletedAt ??= day;
        else order.CompletedAt = null;

        if (order.Id == 0)
        {
            using var tx = _conn.BeginTransaction();
            order.Number = _conn.ExecuteScalar<int>("SELECT IFNULL(MAX(Number), 0) + 1 FROM work_orders", transaction: tx);
            order.CreatedAt = order.CreatedAt == default ? day : order.CreatedAt.Date;
            order.Id = _conn.ExecuteScalar<long>("""
                INSERT INTO work_orders (Number, Title, Type, Priority, Status, Location, Equipment, Description,
                    Assignee, Note, DueDate, Cost, CreatedAt, CompletedAt, ElementGuid, ElementName)
                VALUES (@Number, @Title, @Type, @Priority, @Status, @Location, @Equipment, @Description,
                    @Assignee, @Note, @DueDate, @Cost, @CreatedAt, @CompletedAt, @ElementGuid, @ElementName);
                SELECT last_insert_rowid();
                """, order, tx);
            tx.Commit();
        }
        else
        {
            _conn.Execute("""
                UPDATE work_orders SET Title=@Title, Type=@Type, Priority=@Priority, Status=@Status,
                    Location=@Location, Equipment=@Equipment, Description=@Description, Assignee=@Assignee,
                    Note=@Note, DueDate=@DueDate, Cost=@Cost, CompletedAt=@CompletedAt,
                    ElementGuid=@ElementGuid, ElementName=@ElementName
                WHERE Id=@Id
                """, order);
        }
        return order;
    }

    public void DeleteWorkOrder(long id) => _conn.Execute("DELETE FROM work_orders WHERE Id = @id", new { id });

    // ---------- Preventivni planovi ----------
    public List<MaintenancePlan> GetPlans() =>
        _conn.Query<MaintenancePlan>("SELECT * FROM maintenance_plans ORDER BY Name").ToList();

    public MaintenancePlan SavePlan(MaintenancePlan plan)
    {
        plan.Name = plan.Name.Trim();
        if (plan.Name.Length == 0) throw new ArgumentException("Naziv plana je obavezan.");
        if (plan.IntervalDays < 1) throw new ArgumentException("Interval mora biti bar 1 dan.");

        if (plan.Id == 0)
        {
            plan.Id = _conn.ExecuteScalar<long>("""
                INSERT INTO maintenance_plans (Name, Location, Equipment, IntervalDays, LastDone, Note, ElementGuid, ElementName)
                VALUES (@Name, @Location, @Equipment, @IntervalDays, @LastDone, @Note, @ElementGuid, @ElementName);
                SELECT last_insert_rowid();
                """, plan);
        }
        else
        {
            _conn.Execute("""
                UPDATE maintenance_plans SET Name=@Name, Location=@Location, Equipment=@Equipment,
                    IntervalDays=@IntervalDays, LastDone=@LastDone, Note=@Note,
                    ElementGuid=@ElementGuid, ElementName=@ElementName
                WHERE Id=@Id
                """, plan);
        }
        return plan;
    }

    public void DeletePlan(long id) => _conn.Execute("DELETE FROM maintenance_plans WHERE Id = @id", new { id });

    public void Dispose()
    {
        _conn.Dispose();
        SqliteConnection.ClearAllPools();
    }

    // ---------- Konverzije (datumi kao ISO tekst, iznosi kao invariant tekst) ----------
    private sealed class DateTimeHandler : SqlMapper.TypeHandler<DateTime>
    {
        public override void SetValue(System.Data.IDbDataParameter p, DateTime v) => p.Value = v.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        public override DateTime Parse(object v) => DateTime.Parse((string)v, CultureInfo.InvariantCulture);
    }

    private sealed class NullableDateTimeHandler : SqlMapper.TypeHandler<DateTime?>
    {
        public override void SetValue(System.Data.IDbDataParameter p, DateTime? v) =>
            p.Value = v is { } d ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : DBNull.Value;
        public override DateTime? Parse(object v) =>
            v is null or DBNull ? null : DateTime.Parse((string)v, CultureInfo.InvariantCulture);
    }

    private sealed class DecimalHandler : SqlMapper.TypeHandler<decimal>
    {
        public override void SetValue(System.Data.IDbDataParameter p, decimal v) => p.Value = v.ToString(CultureInfo.InvariantCulture);
        public override decimal Parse(object v) => v switch
        {
            string s => decimal.Parse(s, CultureInfo.InvariantCulture),
            _ => Convert.ToDecimal(v, CultureInfo.InvariantCulture),
        };
    }
}
