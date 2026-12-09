using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SuperAdmin.Data;

namespace SuperAdmin.Controllers;

/// <summary>
/// "New company": adds a company whose database has already been copied from an
/// existing company. Step 1 shows exactly what will be added (nothing written);
/// step 2 writes it after the owner confirms. Owners only.
/// </summary>
[Route("companies/new"), Authorize(Policy = Policies.Owner)]
public sealed class NewCompanyController : Controller
{
    private readonly NewCompanyStore _store;
    public NewCompanyController(NewCompanyStore store) => _store = store;

    public sealed class Form
    {
        public int SourceId { get; set; }
        public int? NewId { get; set; }
        public string Name { get; set; } = "";
        public string Url { get; set; } = "";
        public string NewDatabase { get; set; } = "";
        public bool CopyMenus { get; set; } = true;
        public bool CopySettings { get; set; }
        public bool MakeCopy { get; set; }

        // Company Master
        public string? Address { get; set; }
        public int? Pincode { get; set; }
        public int? StateId { get; set; }
        public int? City { get; set; }
        public string? Logo { get; set; }
        public int? GvPortalId { get; set; } = 0;
        public int? UtilityPortalId { get; set; } = 0;
        public string? WalletType { get; set; }
        public string? WalletTypeR { get; set; }

        // Connection Master
        public string? InventoryDatabase { get; set; }
        public string? SelectDatabase { get; set; }
        public string? DbUser { get; set; }
        public string? DbPassword { get; set; }

        public NewCompanyStore.Request ToRequest() => new(SourceId, NewId, Name, Url, NewDatabase, CopyMenus, CopySettings, MakeCopy)
        {
            Address = Address, Pincode = Pincode, StateId = StateId, City = City, Logo = Logo,
            GvPortalId = GvPortalId, UtilityPortalId = UtilityPortalId, WalletType = WalletType, WalletTypeR = WalletTypeR,
            InventoryDatabase = InventoryDatabase, SelectDatabase = SelectDatabase, DbUser = DbUser, DbPassword = DbPassword,
        };
    }

    public sealed class PageModel
    {
        public Form Form { get; init; } = new();
        public IReadOnlyList<(int Id, string Name)> Sources { get; init; } = [];
        public IReadOnlyList<(int Code, string Name)> States { get; init; } = [];
        public IReadOnlyList<(int Code, string Name, int State)> Cities { get; init; } = [];
        public NewCompanyStore.Plan? Plan { get; init; }
    }

    private async Task<PageModel> PageAsync(Form form, NewCompanyStore.Plan? plan, CancellationToken ct)
    {
        var (states, cities) = await _store.PlacesAsync(ct);
        return new PageModel { Form = form, Sources = await _store.SourcesAsync(ct), States = states, Cities = cities, Plan = plan };
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(int? from, CancellationToken ct) =>
        View(await PageAsync(new Form { SourceId = from ?? 0, NewId = await _store.SuggestIdAsync(ct) }, null, ct));

    /// <summary>Step 1: check everything and show what will be added. Writes nothing.</summary>
    [HttpPost("check")]
    public async Task<IActionResult> Check(Form form, CancellationToken ct) =>
        View("Index", await PageAsync(form, await _store.PlanAsync(form.ToRequest(), ct), ct));

    /// <summary>Step 2: write it (re-checked; one transaction).</summary>
    [HttpPost("create")]
    public async Task<IActionResult> Create(Form form, CancellationToken ct)
    {
        var (plan, newId) = await _store.CreateAsync(form.ToRequest(), User.Identity?.Name ?? "?", ct);
        if (newId == 0)
            return View("Index", await PageAsync(form, plan, ct));

        TempData["Flash"] = $"Company {newId} “{form.Name.Trim()}” is added and its panels now open on database “{form.NewDatabase.Trim()}”"
                          + (string.IsNullOrWhiteSpace(form.InventoryDatabase) ? "" : $" (inventory: “{form.InventoryDatabase.Trim()}”)")
                          + (string.IsNullOrWhiteSpace(form.SelectDatabase) ? "" : $" (select: “{form.SelectDatabase.Trim()}”)")
                          + (plan.Copy is not null ? $" (copied by Super Admin; backup file left at {plan.Copy.BackupFile})" : "") + ". "
                          + $"The database still has {plan.SourceName}'s name, address and GST - change them below.";
        return Redirect($"/company/{newId}/details");
    }
}
