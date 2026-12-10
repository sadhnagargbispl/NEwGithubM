using Dapper;
using Microsoft.Data.SqlClient;

namespace SuperAdmin.Data;

/// <summary>
/// Finds a company's own databases the way its panels find them:
///   * MLM database       - first row of master Proc_GetConnection1 @CompID (Member / Admin panels).
///   * Inventory database - its M_ConnectionMaster row with ConnTypeID = 2 (the franchise panel's
///                          GenConnection reads the same row). Where that row says "localhost,1533"
///                          the SQL server address set in Super Admin is used, as Proc_GetConnection1 does.
/// Returns null when the company has no such connection. Passwords never leave this class.
/// </summary>
public sealed class CompanyDb
{
    private readonly Db _db;
    public CompanyDb(Db db) => _db = db;

    public async Task<string?> ConnectionAsync(int companyId, bool inventory, CancellationToken ct = default)
    {
        await using var c = await _db.OpenAsync(ct);
        string? raw;
        if (!inventory)
        {
            // The panels pass the id as text: Exec Proc_GetConnection1 '1113'
            var row = (IDictionary<string, object?>?)await c.QueryFirstOrDefaultAsync(
                "EXEC dbo.Proc_GetConnection1 @CompID;", new { CompID = companyId.ToString() });
            raw = row is not null && row.TryGetValue("ConnectionString", out var v) ? v?.ToString() : null;
        }
        else
        {
            raw = await c.ExecuteScalarAsync<string?>(
                "SELECT TOP 1 ConnectionString FROM dbo.M_ConnectionMaster WHERE CompanyID = @companyId AND ConnTypeID = 2 ORDER BY ID;",
                new { companyId });
            if (!string.IsNullOrWhiteSpace(raw)
                && await c.ExecuteScalarAsync<int?>("SELECT OBJECT_ID('dbo.Cfg_Feature');") is not null
                && await c.ExecuteScalarAsync<string?>(
                       "SELECT TOP 1 NULLIF(LTRIM(RTRIM(FeatureValue)), N'') FROM dbo.Cfg_Feature WHERE CompanyID = 0 AND FeatureKey = @k AND IsEnabled = 1;",
                       new { k = WebsiteStore.ServerKey }) is { } server)
                raw = raw.Replace("localhost,1533", server);
        }
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var b = new SqlConnectionStringBuilder(raw) { ApplicationName = "Super Admin" };
        if (!raw.Contains("TrustServerCertificate", StringComparison.OrdinalIgnoreCase)) b.TrustServerCertificate = true;
        // The legacy rows carry "Connect Timeout=200000000"; the panels' old client accepts it, but this
        // client turns it into milliseconds and overflows ("millisecondsDelay" out of range). Keep it sane.
        if (b.ConnectTimeout <= 0 || b.ConnectTimeout > 60) b.ConnectTimeout = 30;
        return b.ConnectionString;
    }

    /// <summary>Opens the company's database, or returns why it could not (no exception).</summary>
    public async Task<(SqlConnection? Conn, string? Problem)> OpenAsync(int companyId, bool inventory, CancellationToken ct = default)
    {
        string? cs;
        try { cs = await ConnectionAsync(companyId, inventory, ct); }
        catch (Exception ex) { return (null, "Could not ask the master database for this company's database: " + ex.Message); }
        if (cs is null)
            return (null, inventory
                ? "This company has no Inventory Module connection. Add it in Database connections first."
                : "The master database has no database connection for this company (Proc_GetConnection1 returned nothing).");
        var conn = new SqlConnection(cs);
        try { await conn.OpenAsync(ct); return (conn, null); }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException)
        {
            await conn.DisposeAsync();
            return (null, $"Could not open this company's {(inventory ? "inventory database" : "database")}: " + ex.Message.Split('\n')[0].Trim());
        }
    }
}
