using SuperAdmin.Data;

namespace SuperAdmin.Models;

public sealed class CompanyPageModel
{
    public required CompanyStore.Company Company { get; init; }
    public required string Tab { get; init; }
    public ConfigStore.Layer Layer { get; set; } = new();
    public IReadOnlyList<ConfigStore.Change> Changes { get; set; } = [];

    // Forms tab
    public Catalog.Form? Form { get; set; }
    public ConfigStore.FieldLayer Fields { get; set; } = new();

    // Branding tab: own values + the All-companies values they fall back to
    public ConfigStore.Branding? Brand { get; set; }
    public ConfigStore.Branding? BrandDefault { get; set; }

    // Dashboard tab: titles (show / width come in Layer)
    public ConfigStore.Layer DashLabels { get; set; } = new();

    // Panel settings tab (catalog of converted CompID conditions)
    public string SettingsPanel { get; set; } = "member";
    public string? SettingsPage { get; set; }
    public string? SettingsQuery { get; set; }
    public IReadOnlyList<(string Page, int Count)> SettingsPages { get; set; } = [];
    public IReadOnlyDictionary<string, int> SettingsCountByPanel { get; set; } = new Dictionary<string, int>();
    public IReadOnlyList<SettingsCatalog.Setting> Settings { get; set; } = [];

    // Company details tab (M_CompanyMaster in the company's database);
    // DetailsTyped = what was typed when a save was refused, shown back in the boxes
    public CompanyDetailsStore.Details? Details { get; set; }
    public IReadOnlyDictionary<string, string>? DetailsTyped { get; set; }

    // Websites tab (Cfg_CompanyHost)
    public WebsiteStore.Page? Websites { get; set; }
    public (string? Value, bool On) ServerAddress { get; set; }   // All companies only

    // Company master tab (M_CompanyMasterNew) + state / city lists
    public MasterStore.Master? Master { get; set; }
    public IReadOnlyList<(int Code, string Name)> States { get; set; } = [];
    public IReadOnlyList<(int Code, string Name, int State)> Cities { get; set; } = [];

    // Connections tab (M_ConnectionMaster)
    public IReadOnlyList<MasterStore.Connection> Connections { get; set; } = [];
    public IReadOnlyList<(int Id, string Name)> ConnectionTypes { get; set; } = [];

    // Franchise details tab (the company's INVENTORY database). MLM Details = Company details,
    // only to offer "fill from Company details". Typed = what was typed when a save was refused.
    public CompanyDetailsStore.Details? InvDetails { get; set; }
    public CompanyDetailsStore.Details? MlmDetails { get; set; }
    public FranchiseStore.Section? Ledger { get; set; }
    public FranchiseStore.Section? FConfig { get; set; }
    public IReadOnlyDictionary<string, string>? FranchiseTyped { get; set; }   // "section:Column" → value

    // Menus tab
    public string? MenuProblem { get; set; }   // franchise menu: the inventory database could not be read
    public MenuStore.Panel? MenuPanel { get; set; }
    public IReadOnlyList<MenuStore.MenuRow> Menu { get; set; } = [];
    public IReadOnlyList<MenuStore.MasterRow> MenuMissing { get; set; } = [];
}
