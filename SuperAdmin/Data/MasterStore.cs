using System.Text.RegularExpressions;
using Dapper;
using Microsoft.Data.SqlClient;

namespace SuperAdmin.Data;

/// <summary>
/// The two "masters" of the old Super Admin, per company:
///   * Company master  - the company's row in M_CompanyMasterNew (name, website, address,
///                       state / city, logo, portal IDs, wallets). Same columns and the same
///                       history row (TempCompanyMasterNew) as the old Company Master page.
///   * Connections     - its rows in M_ConnectionMaster (MLM Module / Inventory Module database).
///                       Connection strings are written in the same form as the old
///                       Proc_AddEditConnectionMaster, so the panels read them unchanged.
///                       Passwords are never shown; a connection is saved only if it opens.
/// Every change also goes to the Super Admin change log.
/// </summary>
public sealed partial class MasterStore
{
    private readonly Db _db;
    public MasterStore(Db db) => _db = db;

    // ---------------------------------------------------------------- company master

    public sealed class Master
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public string? Url { get; set; }
        public string? Address { get; set; }
        public int? Pincode { get; set; }
        public int? StateId { get; set; }
        public int? City { get; set; }
        public string? Logo { get; set; }
        public int? GvPortalId { get; set; }
        public int? UtilityPortalId { get; set; }
        public string? WalletType { get; set; }
        public string? WalletTypeR { get; set; }
    }

    /// <summary>Screen name of each editable column (also used in the change log).</summary>
    private static readonly (string Column, string Label, Func<Master, object?> Get)[] MasterFields =
    [
        ("Name", "Company name", x => x.Name),
        ("URL", "Website (URL)", x => x.Url),
        ("Address", "Address", x => x.Address),
        ("Pincode", "Pin code", x => x.Pincode),
        ("StateId", "State", x => x.StateId),
        ("city", "City", x => x.City),
        ("Logo", "Logo", x => x.Logo),
        ("gvPortalCompID", "GV Portal Company ID", x => x.GvPortalId),
        ("UtiLityPortalID", "Utility Portal Company ID", x => x.UtilityPortalId),
        ("WalletType", "M. Wallet", x => x.WalletType),
        ("WalletTypeR", "S. Wallet", x => x.WalletTypeR),
    ];

    [GeneratedRegex(@"^[^\s'""<>;]{1,}$")] private static partial Regex UrlRx();
    [GeneratedRegex(@"^[A-Za-z0-9_.\-]{1,128}$")] private static partial Regex DbNameRx();
    [GeneratedRegex(@"^[A-Za-z0-9_.\-\\]{1,90}(,[0-9]{1,5})?$")] private static partial Regex ServerRx();

    public async Task<Master?> GetMasterAsync(int id, CancellationToken ct = default)
    {
        await using var c = await _db.OpenAsync(ct);
        return await c.QueryFirstOrDefaultAsync<Master>("""
            SELECT ID AS Id, Name, URL AS Url, Address, Pincode, StateId, city AS City, Logo,
                   gvPortalCompID AS GvPortalId, UtiLityPortalID AS UtilityPortalId,
                   LTRIM(RTRIM(WalletType)) AS WalletType, LTRIM(RTRIM(WalletTypeR)) AS WalletTypeR
              FROM dbo.M_CompanyMasterNew WHERE ID = @id;
            """, new { id });
    }

    /// <summary>Checks and saves the company master. Returns (errors, names of what changed).</summary>
    public async Task<(List<string> Errors, List<string> Changed)> SaveMasterAsync(Master n, string by, CancellationToken ct = default)
    {
        var errors = new List<string>();
        n.Name = n.Name?.Trim(); n.Url = n.Url?.Trim(); n.Address = n.Address?.Trim(); n.Logo = NullIfEmpty(n.Logo);
        n.WalletType = NullIfEmpty(n.WalletType)?.ToUpperInvariant(); n.WalletTypeR = NullIfEmpty(n.WalletTypeR)?.ToUpperInvariant();

        if (string.IsNullOrEmpty(n.Name)) errors.Add("Give the company name.");
        else if (n.Name.Length > 150) errors.Add("Company name: at most 150 characters.");
        if (string.IsNullOrEmpty(n.Url)) errors.Add("Give the website (URL) - the panels find the company by it.");
        else if (!UrlRx().IsMatch(n.Url) || n.Url.Length > 300) errors.Add("Website: no spaces, quotes or < > ;, at most 300 characters.");
        if (string.IsNullOrEmpty(n.Address)) errors.Add("Give the address.");
        else if (n.Address.Length > 150) errors.Add("Address: at most 150 characters.");
        if (n.Pincode is not (>= 100000 and <= 999999)) errors.Add("Pin code must be 6 digits.");
        if (n.StateId is not > 0) errors.Add("Choose the state.");
        if (n.City is not > 0) errors.Add("Choose the city.");
        if (n.Logo is not null && (!UrlRx().IsMatch(n.Logo) || n.Logo.Length > 300)) errors.Add("Logo: no spaces, quotes or < > ;, at most 300 characters.");
        if (n.GvPortalId is < 0 || n.UtilityPortalId is < 0) errors.Add("Portal company IDs cannot be below 0.");
        if (n.WalletType is { Length: > 1 } || n.WalletTypeR is { Length: > 1 }) errors.Add("M. Wallet and S. Wallet are one letter each.");
        if (errors.Count > 0) return (errors, []);

        await using var m = await _db.OpenAsync(ct);
        if (n.StateId > 0 && n.City > 0 && await m.ExecuteScalarAsync<int?>("SELECT OBJECT_ID('dbo.M_DistrictMaster');") is not null
            && await m.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.M_DistrictMaster WHERE DistrictCode = @c AND StateCode = @s;", new { c = n.City, s = n.StateId }) == 0)
            errors.Add("The chosen city is not in the chosen state.");
        if (await m.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.M_CompanyMasterNew WHERE ID <> @id AND UPPER(LTRIM(RTRIM(URL))) = UPPER(@url);", new { id = n.Id, url = n.Url }) > 0)
            errors.Add($"Another company already uses the website “{n.Url}”.");
        if (errors.Count > 0) return (errors, []);

        var old = await GetMasterAsync(n.Id, ct);
        if (old is null) return (["This company is not in the master list."], []);
        var changed = MasterFields.Where(f => !Equals(Norm(f.Get(old)), Norm(f.Get(n)))).ToList();
        if (changed.Count == 0) return ([], []);

        await using var tx = m.BeginTransaction();
        await m.ExecuteAsync("""
            UPDATE dbo.M_CompanyMasterNew
               SET Name = @Name, URL = @Url, Address = @Address, Pincode = @Pincode, StateId = @StateId, city = @City,
                   Logo = @Logo, gvPortalCompID = ISNULL(@GvPortalId, 0), UtiLityPortalID = ISNULL(@UtilityPortalId, 0),
                   WalletType = @WalletType, WalletTypeR = @WalletTypeR, LastUpdate = GETDATE()
             WHERE ID = @Id;
            """, n, tx);
        // Same history row as the old Company Master page (Proc_AddEditCompanyMasterNew), when that table is there.
        if (await m.ExecuteScalarAsync<int?>("SELECT OBJECT_ID('dbo.TempCompanyMasterNew');", transaction: tx) is not null)
            await m.ExecuteAsync("""
                INSERT INTO dbo.TempCompanyMasterNew (id, NAME, address, pincode, city, stateid, adddate, lastupdate, createdby, modifiedby, remark,
                                                      isactive, isdelete, URL, Logo, gvPortalCompID, WalletType, WalletTypeR, UtiLityPortalID)
                SELECT id, NAME, address, pincode, city, stateid, adddate, lastupdate, createdby, modifiedby,
                       'Update :- Super Admin ' + @by + ' On ' + REPLACE(CONVERT(varchar, GETDATE(), 106), ' ', '-'),
                       isactive, isdelete, URL, Logo, gvPortalCompID, WalletType, WalletTypeR, UtiLityPortalID
                  FROM dbo.M_CompanyMasterNew WHERE ID = @id;
                """, new { id = n.Id, by = Left(by, 60) }, tx);
        foreach (var f in changed)
            await ConfigStore.LogAsync(m, tx, n.Id, "master", f.Column, "set", Norm(f.Get(old)), Norm(f.Get(n)), by);
        await tx.CommitAsync(ct);
        return ([], changed.Select(f => f.Label).ToList());
    }

    // ---------------------------------------------------------------- connections

    public sealed class Connection
    {
        public int ID { get; init; }
        public int ConnTypeID { get; init; }
        public string? TypeName { get; set; }
        public string? DataSource { get; init; }
        public string? UserId { get; init; }
        public string? DatabaseName { get; init; }
        public bool HasPassword { get; init; }
        public bool? Opens { get; set; }         // null = not tested
        public string? Problem { get; set; }
        internal string? ConnectionString { get; init; }
    }

    public async Task<IReadOnlyList<(int Id, string Name)>> ConnectionTypesAsync(CancellationToken ct = default)
    {
        await using var c = await _db.OpenAsync(ct);
        if (await c.ExecuteScalarAsync<int?>("SELECT OBJECT_ID('dbo.MstConnectionTypeMaster');") is null) return [(1, "MLM Module"), (2, "Inventory Module")];
        return (await c.QueryAsync<(int, string)>(
            "SELECT Id, LTRIM(RTRIM(Type)) FROM dbo.MstConnectionTypeMaster WHERE ISNULL(IsDelete, 0) = 0 ORDER BY Id;")).AsList();
    }

    /// <summary>The company's connections; each one is tried (5 seconds) the way the panels open it.</summary>
    public async Task<IReadOnlyList<Connection>> ConnectionsAsync(int companyId, CancellationToken ct = default)
    {
        await using var c = await _db.OpenAsync(ct);
        var rows = (await c.QueryAsync<Connection>("""
            SELECT ID, ISNULL(ConnTypeID, 1) AS ConnTypeID, DataSource, UserId, DatabaseName, ConnectionString,
                   CAST(CASE WHEN ISNULL(Password, '') <> '' OR ConnectionString LIKE '%PWD=%' OR ConnectionString LIKE '%Password=%' THEN 1 ELSE 0 END AS bit) AS HasPassword
              FROM dbo.M_ConnectionMaster WHERE CompanyID = @companyId ORDER BY ConnTypeID, ID;
            """, new { companyId })).AsList();
        var types = await ConnectionTypesAsync(ct);
        var server = await ServerAddressAsync(c);
        foreach (var r in rows) r.TypeName = types.FirstOrDefault(t => t.Id == r.ConnTypeID).Name ?? $"Type {r.ConnTypeID}";
        await Task.WhenAll(rows.Select(async r => (r.Opens, r.Problem) = await TryOpenAsync(r.ConnectionString, server)));
        return rows;
    }

    /// <summary>Adds (connId 0) or changes a connection. Empty password = keep the current one. Returns an error or null.</summary>
    public async Task<string?> SaveConnectionAsync(int companyId, int connId, int typeId, string? dataSource, string? database,
                                                   string? user, string? password, string by, CancellationToken ct = default)
    {
        dataSource = dataSource?.Trim(); database = database?.Trim(); user = user?.Trim();
        if (string.IsNullOrEmpty(dataSource) || !ServerRx().IsMatch(dataSource)) return "Server: the SQL server address and port, e.g. 43.242.226.223,1533.";
        if (string.IsNullOrEmpty(database) || !DbNameRx().IsMatch(database)) return "Database name: letters, digits, _ - . only.";
        if (string.IsNullOrEmpty(user) || user.Length > 100 || user.IndexOfAny([';', '\'', '"']) >= 0) return "User-Id: required, at most 100 characters, no ; or quotes.";
        if (!string.IsNullOrEmpty(password) && (password.Length > 100 || password.IndexOfAny([';', '\'', '"']) >= 0)) return "Password: at most 100 characters, no ; or quotes.";

        await using var m = await _db.OpenAsync(ct);
        var types = await ConnectionTypesAsync(ct);
        if (types.All(t => t.Id != typeId)) return "Choose the connection type.";

        Connection? old = null;
        if (connId != 0)
        {
            old = await m.QueryFirstOrDefaultAsync<Connection>(
                "SELECT ID, ISNULL(ConnTypeID, 1) AS ConnTypeID, DataSource, UserId, DatabaseName, ConnectionString FROM dbo.M_ConnectionMaster WHERE ID = @connId AND CompanyID = @companyId;",
                new { connId, companyId });
            if (old is null) return "That connection is not this company's.";
        }
        else if (await m.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.M_ConnectionMaster WHERE CompanyID = @companyId AND ConnTypeID = @typeId;", new { companyId, typeId }) > 0)
            return "This company already has a connection of that type - change that one instead.";

        if (string.IsNullOrEmpty(password))
        {
            if (old is null) return "Give the password.";
            password = await m.ExecuteScalarAsync<string?>("SELECT Password FROM dbo.M_ConnectionMaster WHERE ID = @connId;", new { connId });
            if (string.IsNullOrEmpty(password) && !string.IsNullOrEmpty(old.ConnectionString))
                try { password = new SqlConnectionStringBuilder(old.ConnectionString).Password; } catch (ArgumentException) { }
            if (string.IsNullOrEmpty(password)) return "The current password could not be read - type it again.";
        }

        // Same form as the old Proc_AddEditConnectionMaster, so every panel reads it as before.
        var cs = $"Data Source={dataSource};Initial Catalog={database};Integrated Security=false;UID={user};PWD={password};Pooling=False;Connect Timeout=200000000;";
        var (opens, problem) = await TryOpenAsync(cs, await ServerAddressAsync(m));
        if (opens != true) return $"Not saved - the database could not be opened with these details: {problem}";

        var remark = $"{(old is null ? "Insert" : "Update Record")} :- Super Admin {Left(by, 60)} On {DateTime.Now:dd-MMM-yyyy}";
        await using var tx = m.BeginTransaction();
        int id;
        if (old is null)
            id = await m.ExecuteScalarAsync<int>("""
                INSERT INTO dbo.M_ConnectionMaster (CompanyID, ConnTypeID, DataSource, UserId, Password, DatabaseName, ConnectionString)
                OUTPUT CAST(inserted.ID AS int) VALUES (@companyId, @typeId, @dataSource, @user, @password, @database, @cs);
                """, new { companyId, typeId, dataSource, user, password, database, cs }, tx);
        else
        {
            id = connId;
            await m.ExecuteAsync("""
                UPDATE dbo.M_ConnectionMaster SET ConnTypeID = @typeId, DataSource = @dataSource, UserId = @user, Password = @password,
                       DatabaseName = @database, ConnectionString = @cs, Lastupdate = GETDATE()
                 WHERE ID = @connId AND CompanyID = @companyId;
                """, new { companyId, connId, typeId, dataSource, user, password, database, cs }, tx);
        }
        // Same history row as the old page, when the history table matches (it is M_ConnectionMaster + a remark column).
        var colsMain = await m.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID('dbo.M_ConnectionMaster');", transaction: tx);
        var colsHist = await m.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID('dbo.TempConnectionMaster');", transaction: tx);
        if (colsHist == colsMain + 1)
            await m.ExecuteAsync("INSERT INTO dbo.TempConnectionMaster SELECT *, @remark FROM dbo.M_ConnectionMaster WHERE ID = @id;", new { id, remark }, tx);

        var typeName = types.First(t => t.Id == typeId).Name;
        string Show(string? ds, string? db, string? u) => $"{ds} · {db} · {u}";
        await ConfigStore.LogAsync(m, tx, companyId, "connection", $"{typeName} #{id}", old is null ? "add" : "set",
            old is null ? null : Show(old.DataSource, old.DatabaseName, old.UserId),
            Show(dataSource, database, user) + (old is not null && !string.IsNullOrEmpty(password) ? " (password given)" : ""), by);
        await tx.CommitAsync(ct);
        return null;
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>The SQL server address setting Proc_GetConnection1 swaps in for "localhost,1533" (empty = none).</summary>
    private static async Task<string?> ServerAddressAsync(SqlConnection c) =>
        await c.ExecuteScalarAsync<int?>("SELECT OBJECT_ID('dbo.Cfg_Feature');") is null ? null :
        await c.ExecuteScalarAsync<string?>(
            "SELECT TOP 1 NULLIF(LTRIM(RTRIM(FeatureValue)), N'') FROM dbo.Cfg_Feature WHERE CompanyID = 0 AND FeatureKey = @k AND IsEnabled = 1;",
            new { k = WebsiteStore.ServerKey });

    private static async Task<(bool? Opens, string? Problem)> TryOpenAsync(string? cs, string? server)
    {
        if (string.IsNullOrWhiteSpace(cs)) return (false, "no connection string");
        try
        {
            if (server is not null) cs = cs.Replace("localhost,1533", server);
            var b = new SqlConnectionStringBuilder(cs) { ConnectTimeout = 5, Pooling = false, ApplicationName = "Super Admin" };
            if (!cs.Contains("TrustServerCertificate", StringComparison.OrdinalIgnoreCase)) b.TrustServerCertificate = true;
            await using var t = new SqlConnection(b.ConnectionString);
            await t.OpenAsync();
            return (true, null);
        }
        catch (Exception ex) when (ex is SqlException or ArgumentException or InvalidOperationException)
        {
            return (false, ex.Message.Split('\n')[0].Trim());
        }
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string? Norm(object? v) => v is null ? null : v.ToString() is { Length: > 0 } s ? s.Trim() : null;
    private static string Left(string s, int n) => s.Length <= n ? s : s[..n];
}
