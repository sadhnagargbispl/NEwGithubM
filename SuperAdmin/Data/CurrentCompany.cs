namespace SuperAdmin.Data;

/// <summary>
/// Which company the Super Admin is editing right now. Taken from the URL
/// (/company/{id}/...) or, on other pages, from the last company opened.
/// Every settings section in the side menu points at this company.
/// </summary>
public static class CurrentCompany
{
    public const string Cookie = "sa.company";

    /// <summary>The settings sections, in side-menu order (route segment, menu name, icon, one plain line of what it is for).</summary>
    public static readonly (string Tab, string Name, string Icon, string Help)[] Sections =
    [
        ("master", "Company master", "M4 4h16v16H4zM8 8h8M8 12h8M8 16h5",
            "Master record of the company: name, website, address, logo, portal IDs and wallets."),
        ("connections", "Database connections", "M12 3c4.4 0 8 1.3 8 3s-3.6 3-8 3-8-1.3-8-3 3.6-3 8-3ZM4 6v6c0 1.7 3.6 3 8 3s8-1.3 8-3V6M4 12v6c0 1.7 3.6 3 8 3s8-1.3 8-3v-6",
            "Databases the panels open for this company (MLM and Inventory modules)."),
        ("details", "Company details", "M3 21h18M5 21V7l7-4 7 4v14M9 9h1M14 9h1M9 13h1M14 13h1M10 21v-4h4v4",
            "Name, address, tax numbers and contact details printed on bills, invoices and e-mails."),
        ("franchise", "Franchise details", "M3 9l1.5-5h15L21 9M3 9h18M3 9v11h18V9M8 20v-6h8v6M7.5 9a2 2 0 0 1-4.5 0M12 9a2 2 0 0 1-4.5 0M16.5 9a2 2 0 0 1-4.5 0M21 9a2 2 0 0 1-4.5 0",
            "The franchise panel's own copy of the company in the Inventory database: company row, head office party and franchise settings."),
        ("websites", "Websites", "M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18ZM3.6 9h16.8M3.6 15h16.8M12 3a15 15 0 0 1 0 18M12 3a15 15 0 0 0 0 18",
            "Website addresses on which this company's panels open."),
        ("words", "Business Terms", "M4 7V4h16v3M9 20h6M12 4v16",
            "Rename terms such as Sponsor, Left / Right, Kit or Wallet. Leave a field empty to keep the default."),
        ("units", "Point Names (PV / BV)", "M4 6h16M4 12h10M4 18h6",
            "Display names of PV, BV, SP and other point types, and whether they are shown. Only the displayed name changes; the stored code stays the same."),
        ("forms", "Joining & Profile Forms","M9 11l3 3L22 4M21 12v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11",
            "Which fields the joining and profile forms show, which are required, and their labels."),
        ("branding", "Logo & Colours","M12 2a10 10 0 1 0 10 10c0-1.1-.9-2-2-2h-3a2 2 0 0 1-2-2V5c0-1.7-1.3-3-3-3Z",
            "Logo, colours, browser icon and footer of the panels, with a live preview."),
        ("menus", "Menus", "M3 6h18M3 12h18M3 18h18",
            "Rename, reorder, show or hide items in the panels' side menu."),
        ("dashboard", "Member dashboard", "M3 3h7v9H3zM14 3h7v5h-7zM14 12h7v9h-7zM3 16h7v5H3z",
            "Tiles on the member home page: visibility, width and title."),
        ("panel", "Panel settings", "M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6ZM19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1Z",
            "Turn page behaviours on or off for this company, page by page."),
        ("changes", "Change log", "M12 8v4l3 3M3.05 11a9 9 0 1 1 .5 4M3 4v7h7",
            "Every change made for this company: when, what and by whom."),
    ];

    /// <summary>Company id from the URL, else the remembered one, else null (none picked yet).</summary>
    public static int? Get(HttpContext ctx)
    {
        if (ctx.Request.RouteValues.TryGetValue("id", out var r) && ctx.Request.Path.StartsWithSegments("/company")
            && int.TryParse(r?.ToString(), out var fromUrl)) return fromUrl;
        return int.TryParse(ctx.Request.Cookies[Cookie], out var remembered) ? remembered : null;
    }
}
