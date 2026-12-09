using System.Text.Json;
using System.Text.Json.Serialization;

namespace SuperAdmin.Data;

/// <summary>
/// The settings that replace the panels' hard-coded company (CompID) conditions.
/// Listed in SuperAdminConfig/catalog/settings.json (every *.json there is read);
/// the panels read each key with PanelConfig.IsOn / Text / Number / Label and
/// fall back to today's behaviour when nothing is set. Files are re-read when
/// they change, so a new batch of converted pages shows up without a restart.
/// </summary>
public sealed class SettingsCatalog
{
    public sealed class Setting
    {
        public string Key { get; init; } = "";
        public string Panel { get; init; } = "";
        public string Page { get; init; } = "";
        public string Kind { get; init; } = "switch";   // switch | text | number | label
        public string Label { get; init; } = "";
        public string? Today { get; init; }
        public string? Where { get; init; }

        /// <summary>
        /// True for switches that choose WHICH query / procedure / save statement /
        /// data layout runs. Turning one on for a company whose database is shaped
        /// differently can break that page - Super Admin warns and asks first.
        /// </summary>
        public bool Advanced => AdvancedKey.IsMatch(Key)
            || Label.StartsWith("Advanced", StringComparison.OrdinalIgnoreCase)
            || (Label + " " + Today).Contains("break", StringComparison.OrdinalIgnoreCase);
    }

    private static readonly System.Text.RegularExpressions.Regex AdvancedKey = new(
        @"(auto_verif|layout|query|_sp_|use_sp|sp_view|net_pay|tolerate|matched_bv|\.save_|username_as_id|lookup_|kit_list|balance_|activate_|create_purchase|product_list|r_filter|r_group|r_sum|unit_ev|tree_js|rp_tree|three_legs|depth_\d|reset_kyc|company_kyc|edit_rules|show_level_income_matching|show_downline_income_upline)",
        System.Text.RegularExpressions.RegexOptions.Compiled);

    private sealed class FileShape
    {
        public List<Setting> Settings { get; init; } = [];
    }

    public static readonly (string Key, string Name)[] PanelNames =
        [("member", "Member cPanel"), ("admin", "Admin panel"), ("franchise", "Franchise panel")];

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    private readonly string _folder;
    private readonly ILogger<SettingsCatalog> _log;
    private readonly object _gate = new();
    private string _stamp = "";
    private IReadOnlyList<Setting> _all = [];
    private IReadOnlyDictionary<string, Setting> _byKey = new Dictionary<string, Setting>();

    public SettingsCatalog(IConfiguration config, IWebHostEnvironment env, ILogger<SettingsCatalog> log)
    {
        _folder = Path.GetFullPath(config["Catalog:Folder"] ?? Path.Combine(env.ContentRootPath, "..", "SuperAdminConfig", "catalog"));
        _log = log;
    }

    public IReadOnlyList<Setting> All { get { Refresh(); return _all; } }

    public Setting? Find(string key) { Refresh(); return _byKey.TryGetValue(key, out var s) ? s : null; }

    private void Refresh()
    {
        if (!Directory.Exists(_folder)) return;
        var files = Directory.GetFiles(_folder, "*.json").OrderBy(f => f).ToArray();
        var stamp = string.Join("|", files.Select(f => f + File.GetLastWriteTimeUtc(f).Ticks));
        if (stamp == _stamp) return;

        lock (_gate)
        {
            if (stamp == _stamp) return;
            var all = new List<Setting>();
            foreach (var f in files)
            {
                try
                {
                    var shape = JsonSerializer.Deserialize<FileShape>(File.ReadAllText(f), Json);
                    all.AddRange((shape?.Settings ?? []).Where(Valid));
                }
                catch (Exception ex)
                {
                    // A half-written file (an agent still working) must not break the page.
                    _log.LogWarning(ex, "Catalog file {File} could not be read; skipped for now", f);
                }
            }
            // First file wins if two list the same key.
            var byKey = new Dictionary<string, Setting>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in all) byKey.TryAdd(s.Key, s);
            _all = byKey.Values.OrderBy(s => s.Panel).ThenBy(s => s.Page, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Label).ToList();
            _byKey = byKey;
            _stamp = stamp;
        }
    }

    private static readonly System.Text.RegularExpressions.Regex KeyShape = new(@"^[a-z0-9_.]{3,100}$");

    private static bool Valid(Setting s) =>
        KeyShape.IsMatch(s.Key) && s.Kind is "switch" or "text" or "number" or "label" && !string.IsNullOrWhiteSpace(s.Label);
}

/// <summary>
/// Reads the catalogue's "today" text of a switch ("On for 1108, 1111 - off for others",
/// "On for all companies except 1074", "Off for 1110 - on for others" ...) and says whether the
/// panel has it on or off for one company right now. Null = the text has no clear rule.
/// </summary>
public static class TodayRule
{
    private static readonly System.Text.RegularExpressions.Regex Item = new(@"^\s*(\d+)\s*(?:-\s*(\d+))?\s*$");

    private static HashSet<int>? Ids(string list)
    {
        var set = new HashSet<int>();
        foreach (var part in list.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var m = Item.Match(part);
            if (!m.Success) return null;
            var a = int.Parse(m.Groups[1].Value);
            var b = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : a;
            if (b < a || b - a > 1000) return null;
            for (var i = a; i <= b; i++) set.Add(i);
        }
        return set.Count > 0 ? set : null;
    }

    public static bool? For(string? today, int companyId)
    {
        if (string.IsNullOrWhiteSpace(today) || companyId <= 0) return null;
        var t = today.Trim();
        var paren = t.IndexOf(" (", StringComparison.Ordinal);
        if (paren > 0) t = t[..paren];
        if (System.Text.RegularExpressions.Regex.IsMatch(t, @"^On\s*(\(shown\)\s*)?for (every|all) compan(y|ies)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return true;

        var m = System.Text.RegularExpressions.Regex.Match(t, @"^On for (?:all|every|everyone)(?: compan(?:y|ies))? except ([\d,\s-]+?)\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (m.Success) return Ids(m.Groups[1].Value) is { } ex ? !ex.Contains(companyId) : null;

        m = System.Text.RegularExpressions.Regex.Match(t, @"^Off for ([\d,\s-]+?)\s+-\s+on for others$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (m.Success) return Ids(m.Groups[1].Value) is { } off ? !off.Contains(companyId) : null;

        m = System.Text.RegularExpressions.Regex.Match(t, @"^(?:Effectively )?On for ([\d,\s-]+?)(?:\s+only)?(?:\s+-\s+off for others)?\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (m.Success) return Ids(m.Groups[1].Value) is { } on ? on.Contains(companyId) : null;
        return null;
    }
}
