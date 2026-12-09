using Dapper;

namespace SuperAdmin.Data;

/// <summary>Numbers for the home dashboard - all read from the master database, nothing fixed in code.</summary>
public sealed class DashboardStore
{
    private readonly Db _db;
    public DashboardStore(Db db) => _db = db;

    public const int Weeks = 12;

    public sealed record WeekCount(DateTime WeekStart, int Count);
    public sealed record NamedCount(string Name, int Count, int? CompanyId = null);
    public sealed record Attention(int CompanyId, string? Name, string Problem, string Tab);

    public sealed class Summary
    {
        public int Companies { get; init; }
        public int Active { get; init; }
        public int Customised { get; init; }
        public int ChangesInWindow { get; init; }
        public int ChangesPrevWindow { get; init; }
        public IReadOnlyList<WeekCount> PerWeek { get; init; } = [];
        public IReadOnlyList<NamedCount> TopCompanies { get; init; } = [];
        public IReadOnlyList<NamedCount> ByArea { get; init; } = [];
        public IReadOnlyList<Attention> NeedsAttention { get; init; } = [];
    }

    /// <summary>Friendly names for Cfg_ChangeLog.Area; anything unknown is shown capitalised.</summary>
    public static string AreaName(string? area) => (area ?? "").ToLowerInvariant() switch
    {
        "label" => "Business terms",
        "valuetype" or "unit" => "Point names",
        "feature" or "rule" => "Panel settings",
        "formfield" or "form" => "Joining & profile forms",
        "brand" or "branding" => "Logo & colours",
        "dashboard" => "Member dashboard",
        "menu" => "Menus",
        "master" => "Company master",
        "connection" => "Database connections",
        "details" or "company" => "Company details",
        "website" or "host" => "Websites",
        "database" => "Database names",
        "" => "Other",
        var a => char.ToUpperInvariant(a[0]) + a[1..],
    };

    public async Task<Summary> GetAsync(CancellationToken ct = default)
    {
        await using var c = await _db.OpenAsync(ct);
        var today = DateTime.Today;
        // Weeks start on Monday; the window is the current week plus the 11 before it.
        var thisMonday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var from = thisMonday.AddDays(-7 * (Weeks - 1));
        var prevFrom = from.AddDays(-7 * Weeks);

        using var grid = await c.QueryMultipleAsync("""
            SELECT COUNT(*) AS Companies, SUM(CASE WHEN IsActive = 1 THEN 1 ELSE 0 END) AS Active
              FROM dbo.M_CompanyMasterNew;

            SELECT COUNT(DISTINCT CompanyID) FROM (
                SELECT CompanyID FROM dbo.Cfg_Label UNION ALL SELECT CompanyID FROM dbo.Cfg_ValueType
                UNION ALL SELECT CompanyID FROM dbo.Cfg_Feature UNION ALL SELECT CompanyID FROM dbo.Cfg_FormField) x
             WHERE CompanyID IN (SELECT ID FROM dbo.M_CompanyMasterNew);

            SELECT SUM(CASE WHEN ChangedAt >= @from THEN 1 ELSE 0 END),
                   SUM(CASE WHEN ChangedAt >= @prevFrom AND ChangedAt < @from THEN 1 ELSE 0 END)
              FROM dbo.Cfg_ChangeLog WHERE ChangedAt >= @prevFrom;

            SELECT CAST(ChangedAt AS date) AS Day, COUNT(*) AS N
              FROM dbo.Cfg_ChangeLog WHERE ChangedAt >= @from
             GROUP BY CAST(ChangedAt AS date);

            SELECT TOP 8 m.Name, m.ID AS CompanyId,
                   (SELECT COUNT(*) FROM dbo.Cfg_Label     WHERE CompanyID = m.ID)
                 + (SELECT COUNT(*) FROM dbo.Cfg_ValueType WHERE CompanyID = m.ID)
                 + (SELECT COUNT(*) FROM dbo.Cfg_Feature   WHERE CompanyID = m.ID)
                 + (SELECT COUNT(*) FROM dbo.Cfg_FormField WHERE CompanyID = m.ID) AS N
              FROM dbo.M_CompanyMasterNew m
             ORDER BY N DESC, m.Name;

            SELECT Area, COUNT(*) AS N FROM dbo.Cfg_ChangeLog WHERE ChangedAt >= @from GROUP BY Area;

            SELECT m.ID AS CompanyId, m.Name,
                   CASE WHEN NOT EXISTS (SELECT 1 FROM dbo.M_ConnectionMaster k WHERE k.CompanyID = m.ID AND k.ConnTypeID = 1)
                        THEN 'conn' ELSE '' END AS NoConn,
                   CASE WHEN ISNULL(LTRIM(RTRIM(m.URL)), '') = '' THEN 'url' ELSE '' END AS NoUrl
              FROM dbo.M_CompanyMasterNew m
             WHERE m.IsActive = 1
             ORDER BY m.ID DESC;
            """, new { from, prevFrom });

        var counts = await grid.ReadFirstAsync<(int Companies, int? Active)>();
        var customised = await grid.ReadFirstAsync<int>();
        var window = await grid.ReadFirstAsync<(int? Now, int? Prev)>();
        var days = (await grid.ReadAsync<(DateTime Day, int N)>()).ToList();
        var top = (await grid.ReadAsync<(string? Name, int CompanyId, int N)>())
            .Where(x => x.N > 0).Select(x => new NamedCount(x.Name ?? $"Company {x.CompanyId}", x.N, x.CompanyId)).ToList();
        var areas = (await grid.ReadAsync<(string? Area, int N)>())
            .GroupBy(x => AreaName(x.Area)).Select(g => new NamedCount(g.Key, g.Sum(x => x.N)))
            .OrderByDescending(x => x.Count).ToList();
        var attention = new List<Attention>();
        foreach (var r in await grid.ReadAsync<(int CompanyId, string? Name, string NoConn, string NoUrl)>())
        {
            if (r.NoConn.Length > 0) attention.Add(new(r.CompanyId, r.Name, "No MLM database connection", "connections"));
            if (r.NoUrl.Length > 0) attention.Add(new(r.CompanyId, r.Name, "No website address", "master"));
        }

        var perWeek = Enumerable.Range(0, Weeks).Select(i => from.AddDays(7 * i))
            .Select(w => new WeekCount(w, days.Where(d => d.Day >= w && d.Day < w.AddDays(7)).Sum(d => d.N))).ToList();

        return new Summary
        {
            Companies = counts.Companies,
            Active = counts.Active ?? 0,
            Customised = customised,
            ChangesInWindow = window.Now ?? 0,
            ChangesPrevWindow = window.Prev ?? 0,
            PerWeek = perWeek,
            TopCompanies = top,
            ByArea = areas,
            NeedsAttention = attention,
        };
    }
}
