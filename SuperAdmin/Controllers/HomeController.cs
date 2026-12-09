using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SuperAdmin.Data;
using SuperAdmin.Models;

namespace SuperAdmin.Controllers;

public sealed class HomeController : Controller
{
    private readonly CompanyStore _companies;
    private readonly DashboardStore _dashboard;

    public HomeController(CompanyStore companies, DashboardStore dashboard)
    {
        _companies = companies;
        _dashboard = dashboard;
    }

    /// <summary>Dashboard: companies, settings changes and what needs attention.</summary>
    [HttpGet("/")]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await _dashboard.GetAsync(ct));

    /// <summary>All companies, with how much Super Admin has set for each.</summary>
    [HttpGet("/companies")]
    public async Task<IActionResult> Companies(string? q, string? status, int page = 1, CancellationToken ct = default)
    {
        const int pageSize = 20;
        var all = await _companies.ListAsync(ct);
        IEnumerable<CompanyStore.Company> found = all;
        if (!string.IsNullOrWhiteSpace(q))
            found = found.Where(c => (c.Name ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)
                                  || (c.Url ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)
                                  || c.Id.ToString() == q.Trim());
        // Status filter: "active", "inactive", anything else = all.
        status = status?.Trim().ToLowerInvariant();
        if (status == "active") found = found.Where(c => c.IsActive);
        else if (status == "inactive") found = found.Where(c => !c.IsActive);
        else status = "all";

        var matched = found.ToList();
        var pages = Math.Max(1, (int)Math.Ceiling(matched.Count / (double)pageSize));
        page = Math.Clamp(page, 1, pages);

        ViewBag.Query = q;
        ViewBag.Status = status;
        ViewBag.Page = page;
        ViewBag.Pages = pages;
        ViewBag.PageSize = pageSize;
        ViewBag.Matched = matched.Count;
        ViewBag.Total = all.Count;
        ViewBag.ActiveCount = all.Count(c => c.IsActive);
        ViewBag.InactiveCount = all.Count(c => !c.IsActive);
        return View(matched.Skip((page - 1) * pageSize).Take(pageSize).ToList());
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() =>
        View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
