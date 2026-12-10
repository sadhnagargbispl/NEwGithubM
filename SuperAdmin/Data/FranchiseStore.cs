using System.Globalization;
using Dapper;
using Microsoft.Data.SqlClient;

namespace SuperAdmin.Data;

/// <summary>
/// The franchise panel's own company data in the company's INVENTORY database
/// (the company row itself, M_CompanyMaster, is edited through CompanyDetailsStore with inventory = true):
///   * Head office party - the company's own row in M_LedgerMaster (PartyCode = the WR party code,
///                         Panel setting franchise.wr_party_code, "WR" when not set). Franchise rows
///                         (S01, S02 ...) are never touched here.
///   * Franchise settings - the M_ConfigMaster values the franchise panel reads: bill number prefix,
///                         ID upgrade allowed, FPV offer window. M_ConfigMaster has one row; a save is
///                         refused if it has more or none.
/// Only changed values are written; each change goes to the change log (area "franchise").
/// </summary>
public sealed class FranchiseStore
{
    private readonly Db _db;
    private readonly CompanyDb _companyDb;
    public FranchiseStore(Db db, CompanyDb companyDb) { _db = db; _companyDb = companyDb; }

    public const string WrCodeKey = "franchise.wr_party_code";
    private const string WrCodeToday = "WR";   // what the franchise panel uses when nothing is set

    /// <summary>Column, screen label, group, hint, kind (text | multiline | state | number | phone | email | gst | pan | yn | day | date).</summary>
    public sealed record Field(string Column, string Label, string Group, string? Hint = null, string Kind = "text");

    public static readonly Field[] LedgerFields =
    [
        new("PartyName", "Name", "Head office", "Printed as the seller on franchise bills"),
        new("ContactPerson", "Contact person", "Head office"),
        new("Address1", "Address line 1", "Address"),
        new("Address2", "Address line 2", "Address"),
        new("CityName", "City", "Address"),
        new("Tehsil", "Tehsil", "Address"),
        new("StateCode", "State", "Address", "Decides GST type (CGST+SGST or IGST) on franchise bills", "state"),
        new("PinCode", "Pin code", "Address", null, "pin"),
        new("PhoneNo", "Phone", "Contact", null, "phone"),
        new("MobileNo", "Mobile", "Contact", "Digits only", "mobile"),
        new("E_MailAdd", "Email", "Contact", null, "email"),
        new("TinNo", "GST number", "Tax", "15 characters, e.g. 08ABCDE1234F1Z5", "gst"),
        new("PanNo", "PAN", "Tax", "e.g. ABCDE1234F", "pan"),
    ];

    public static readonly Field[] ConfigFields =
    [
        new("BillPrefix", "Bill number prefix", "Bills", "Start of every franchise bill number: PREFIX/party/series/number"),
        new("CanIDBeUpgraded", "Members can upgrade their ID", "Bills", "Yes = the bill offers “Upgrade” for a member with a kit. No = only Repurchase, and the “Combination bill” menu is hidden", "yn"),
        new("FPVOfferFrom", "FPV offer: from day of month", "FPV offer", "FPV invoices are allowed only between these days of each month (1-31)", "day"),
        new("FPVOfferTo", "FPV offer: to day of month", "FPV offer", null, "day"),
        new("FPVOfferTill", "FPV offer: last date", "FPV offer", "After this date no FPV invoice is allowed", "date"),
    ];

    public sealed class Section
    {
        public bool Reachable { get; init; }
        public string? Problem { get; init; }
        public string? Key { get; init; }                 // the WR party code the row was found by
        public Dictionary<string, string?> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> MaxLength { get; } = new(StringComparer.OrdinalIgnoreCase);   // text columns; -1 = max
        public List<(int Code, string Name)> States { get; } = [];
    }

    // ---------------------------------------------------------------- WR party code

    /// <summary>The company's WR party code: its own Panel setting, else All companies, else "WR".</summary>
    public async Task<string> WrCodeAsync(int companyId, CancellationToken ct = default)
    {
        await using var m = await _db.OpenAsync(ct);
        var v = await m.ExecuteScalarAsync<string?>("""
            SELECT TOP 1 NULLIF(LTRIM(RTRIM(FeatureValue)), N'') FROM dbo.Cfg_Feature
             WHERE CompanyID IN (@companyId, 0) AND FeatureKey = @k AND IsEnabled = 1
             ORDER BY CompanyID DESC;
            """, new { companyId, k = WrCodeKey });
        return string.IsNullOrWhiteSpace(v) ? WrCodeToday : v.Trim();
    }

    // ---------------------------------------------------------------- read

    public async Task<Section> LedgerAsync(int companyId, CancellationToken ct = default)
    {
        var wr = await WrCodeAsync(companyId, ct);
        var (c, problem) = await _companyDb.OpenAsync(companyId, inventory: true, ct);
        if (c is null) return new Section { Problem = problem };
        await using (c)
        {
            try
            {
                var cols = await ColumnsAsync(c, "M_LedgerMaster");
                if (cols.Count == 0) return new Section { Problem = "The inventory database has no M_LedgerMaster table." };
                var shown = LedgerFields.Where(f => cols.ContainsKey(f.Column)).ToList();
                var rows = (await c.QueryAsync(
                    "SELECT " + string.Join(", ", shown.Select(f => $"CAST([{f.Column}] AS nvarchar(max)) AS [{f.Column}]"))
                    + " FROM dbo.M_LedgerMaster WHERE PartyCode = @wr;", new { wr })).Cast<IDictionary<string, object?>>().ToList();
                if (rows.Count != 1)
                    return new Section { Problem = rows.Count == 0
                        ? $"The inventory database has no party with code “{wr}” (the head office party). Check the WR party code in Panel settings → Franchise panel."
                        : $"The inventory database has {rows.Count} parties with code “{wr}” - fix this in the database first; nothing is changed here." };

                var s = new Section { Reachable = true, Key = wr };
                foreach (var f in shown)
                {
                    s.Values[f.Column] = Clean(f, rows[0][f.Column]?.ToString());
                    s.MaxLength[f.Column] = cols[f.Column];
                }
                await StatesAsync(c, s);
                return s;
            }
            catch (SqlException ex) { return new Section { Problem = "Could not read the head office party: " + ex.Message }; }
        }
    }

    public async Task<Section> ConfigAsync(int companyId, CancellationToken ct = default)
    {
        var (c, problem) = await _companyDb.OpenAsync(companyId, inventory: true, ct);
        if (c is null) return new Section { Problem = problem };
        await using (c)
        {
            try
            {
                var cols = await ColumnsAsync(c, "M_ConfigMaster");
                if (cols.Count == 0) return new Section { Problem = "The inventory database has no M_ConfigMaster table." };
                var shown = ConfigFields.Where(f => cols.ContainsKey(f.Column)).ToList();
                var rows = (await c.QueryAsync(
                    "SELECT " + string.Join(", ", shown.Select(f => f.Kind == "date"
                        ? $"CONVERT(varchar(10), [{f.Column}], 23) AS [{f.Column}]"
                        : $"CAST([{f.Column}] AS nvarchar(max)) AS [{f.Column}]"))
                    + " FROM dbo.M_ConfigMaster;")).Cast<IDictionary<string, object?>>().ToList();
                if (rows.Count != 1)
                    return new Section { Problem = $"M_ConfigMaster should have exactly one row; this inventory database has {rows.Count}. Nothing is changed here." };

                var s = new Section { Reachable = true };
                foreach (var f in shown)
                {
                    s.Values[f.Column] = Clean(f, rows[0][f.Column]?.ToString());
                    s.MaxLength[f.Column] = cols[f.Column];
                }
                return s;
            }
            catch (SqlException ex) { return new Section { Problem = "Could not read the franchise settings: " + ex.Message }; }
        }
    }

    // ---------------------------------------------------------------- check typed values

    /// <summary>Checks typed values against the current ones. Returns (errors, cleaned values of the fields shown).</summary>
    public static (List<string> Errors, Dictionary<string, string> Typed) Check(IEnumerable<Field> fields, Section current, Func<string, string?> form)
    {
        var errors = new List<string>();
        var typed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in fields.Where(f => current.Values.ContainsKey(f.Column)))
        {
            var v = (form(f.Column) ?? "").Trim();
            if (f.Kind is "gst" or "pan") v = v.ToUpperInvariant();
            if (f.Kind is "yn") v = v.ToUpperInvariant();
            v = System.Text.RegularExpressions.Regex.Replace(v, @"\s+", " ");
            typed[f.Column] = v;
            if (string.Equals(current.Values[f.Column] ?? "", v, StringComparison.Ordinal)) continue;

            var max = current.MaxLength[f.Column];
            if (f.Kind is "text" or "phone" or "email" or "gst" or "pan" && max > 0 && v.Length > max) { errors.Add($"{f.Label}: up to {max} characters."); continue; }
            var bad = f.Kind switch
            {
                "gst" => v.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(v, @"^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][0-9A-Z]Z[0-9A-Z]$") ? "not a valid GST number (15 characters, e.g. 08ABCDE1234F1Z5)" : null,
                "pan" => v.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(v, @"^[A-Z]{5}[0-9]{4}[A-Z]$") ? "not a valid PAN (e.g. ABCDE1234F)" : null,
                "phone" => v.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(v, @"^[0-9+\-\s/,]{6,40}$") ? "digits only (spaces, +, - allowed)" : null,
                "email" => v.Length > 0 && !System.Net.Mail.MailAddress.TryCreate(v, out _) ? "not a valid email address" : null,
                "mobile" => !System.Text.RegularExpressions.Regex.IsMatch(v, @"^[0-9]{10,12}$") ? "10 to 12 digits" : null,
                "pin" => !System.Text.RegularExpressions.Regex.IsMatch(v, @"^[0-9]{6}$") ? "6 digits" : null,
                "state" => !int.TryParse(v, out var code) || (current.States.Count > 0 && current.States.All(s => s.Code != code)) ? "choose a state from the list" : null,
                "yn" => v is not ("Y" or "N") ? "choose Yes or No" : null,
                "day" => !int.TryParse(v, out var d) || d is < 1 or > 31 ? "a day of the month, 1 to 31" : null,
                "date" => !DateTime.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? "choose a date" : null,
                _ => null,
            };
            if (f.Column is "PartyName" or "BillPrefix" && v.Length == 0) bad = "cannot be empty";
            if (bad is not null) errors.Add($"{f.Label}: {bad}.");
        }
        if (typed.TryGetValue("FPVOfferFrom", out var from) && typed.TryGetValue("FPVOfferTo", out var to)
            && int.TryParse(from, out var a) && int.TryParse(to, out var b) && a > b)
            errors.Add("FPV offer: the “from” day must not be after the “to” day.");
        return (errors, typed);
    }

    // ---------------------------------------------------------------- save

    /// <summary>Saves the head office party. Returns the labels of the changed fields.</summary>
    public Task<List<string>> SaveLedgerAsync(int companyId, IReadOnlyDictionary<string, string> typed, string by, CancellationToken ct = default) =>
        SaveAsync(companyId, LedgerFields, typed, by, ct, ledger: true);

    /// <summary>Saves the franchise settings. Returns the labels of the changed fields.</summary>
    public Task<List<string>> SaveConfigAsync(int companyId, IReadOnlyDictionary<string, string> typed, string by, CancellationToken ct = default) =>
        SaveAsync(companyId, ConfigFields, typed, by, ct, ledger: false);

    private async Task<List<string>> SaveAsync(int companyId, Field[] fields, IReadOnlyDictionary<string, string> typed, string by,
                                               CancellationToken ct, bool ledger)
    {
        var current = ledger ? await LedgerAsync(companyId, ct) : await ConfigAsync(companyId, ct);
        if (!current.Reachable) throw new InvalidOperationException(current.Problem);
        var changes = fields.Where(f => current.Values.ContainsKey(f.Column) && typed.TryGetValue(f.Column, out var v)
                                        && !string.Equals(current.Values[f.Column] ?? "", v, StringComparison.Ordinal)).ToList();
        if (changes.Count == 0) return [];

        // Column names come from the fixed lists above, never from the request.
        var p = new DynamicParameters();
        var sets = new List<string>();
        for (var i = 0; i < changes.Count; i++)
        {
            var f = changes[i];
            var v = typed[f.Column];
            object? value = f.Kind switch
            {
                "state" or "pin" or "mobile" => decimal.Parse(v, CultureInfo.InvariantCulture),
                "day" => int.Parse(v, CultureInfo.InvariantCulture),
                "date" => DateTime.ParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                _ => v,
            };
            p.Add($"v{i}", value);
            sets.Add($"[{f.Column}] = @v{i}");
        }

        var (c, problem) = await _companyDb.OpenAsync(companyId, inventory: true, ct);
        if (c is null) throw new InvalidOperationException(problem);
        await using (c)
        {
            await using var tx = (SqlTransaction)await c.BeginTransactionAsync(ct);
            string sql;
            if (ledger)
            {
                p.Add("wr", current.Key);
                if ((await ColumnsAsync(c, "M_LedgerMaster", tx)).TryGetValue("LastModified", out var lmMax))
                {
                    var stamp = Stamp(by);
                    if (lmMax > 0 && stamp.Length > lmMax) stamp = stamp[..lmMax];
                    p.Add("stamp", stamp); sets.Add("LastModified = @stamp");
                }
                sql = $"UPDATE dbo.M_LedgerMaster SET {string.Join(", ", sets)} WHERE PartyCode = @wr;";
            }
            else sql = $"UPDATE dbo.M_ConfigMaster SET {string.Join(", ", sets)};";
            var n = await c.ExecuteAsync(sql, p, tx);
            // Exactly the one row seen on the screen - anything else is undone.
            if (n != 1) { await tx.RollbackAsync(ct); throw new InvalidOperationException($"Expected to change 1 row but it would change {n}; nothing was saved."); }
            await tx.CommitAsync(ct);
        }

        await using var m = await _db.OpenAsync(ct);
        await using var mtx = m.BeginTransaction();
        foreach (var f in changes)
            await ConfigStore.LogAsync(m, mtx, companyId, "franchise", (ledger ? $"inv.ledger.{current.Key}." : "inv.config.") + f.Column,
                                       "update", current.Values[f.Column], typed[f.Column], by);
        await mtx.CommitAsync(ct);
        return changes.Select(f => f.Label).ToList();
    }

    // ---------------------------------------------------------------- helpers

    private static async Task<Dictionary<string, int>> ColumnsAsync(SqlConnection c, string table, SqlTransaction? tx = null) =>
        (await c.QueryAsync<(string Name, int MaxLen)>("""
            SELECT name, CASE WHEN max_length = -1 THEN -1
                              WHEN TYPE_NAME(system_type_id) IN ('nvarchar', 'nchar') THEN max_length / 2
                              ELSE max_length END
              FROM sys.columns WHERE object_id = OBJECT_ID(@t);
            """, new { t = "dbo." + table }, tx)).ToDictionary(x => x.Name, x => x.MaxLen, StringComparer.OrdinalIgnoreCase);

    private static async Task StatesAsync(SqlConnection c, Section s)
    {
        try
        {
            s.States.AddRange(await c.QueryAsync<(int, string)>("""
                SELECT CAST(StateCode AS int), LTRIM(RTRIM(StateName)) FROM dbo.M_StateDivMaster
                 WHERE ISNULL(ActiveStatus, 'Y') = 'Y' ORDER BY StateName;
                """));
        }
        catch (SqlException) { /* no state list in this database - the code is typed in instead */ }
    }

    // "24.00" → "24", "Y " → "Y"
    private static string? Clean(Field f, string? v)
    {
        v = v?.Trim();
        if (f.Kind is "state" or "pin" or "mobile" or "day"
            && decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var n))
            v = decimal.Truncate(n).ToString(CultureInfo.InvariantCulture);
        if (f.Kind is "mobile" && v == "0") v = "";
        return v;
    }

    private static string Stamp(string by) => $"Super Admin: {by} {DateTime.Now:dd-MMM-yyyy HH:mm}";
}
