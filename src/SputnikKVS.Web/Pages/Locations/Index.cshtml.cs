using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SputnikKVS.Web.Data;
using SputnikKVS.Web.Services;

namespace SputnikKVS.Web.Pages.Locations;

public class IndexModel(AppDbContext db, Dnevnik dnevnik) : PageModel
{
    public List<Location> Locations { get; private set; } = [];

    [BindProperty, Required(ErrorMessage = "Vpiši ime kraja."), MaxLength(100)]
    public string NewName { get; set; } = "";

    public async Task OnGetAsync() => Locations = await db.Locations.OrderBy(l => l.Name).ToListAsync();

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
        {
            await OnGetAsync();
            return Page();
        }
        var name = NewName.Trim();
        var all = await db.Locations.Select(l => l.Name).ToListAsync();
        if (all.Any(n => string.Equals(n, name, StringComparison.CurrentCultureIgnoreCase)))
        {
            TempData["Error"] = $"Kraj »{name}« že obstaja.";
            return RedirectToPage();
        }
        var loc = new Location { Name = name };
        db.Locations.Add(loc);
        await db.SaveChangesAsync();
        dnevnik.Zapisi(SputnikKVS.Web.Auth.TrenutniUporabnik.Id(User), "Kraj dodan", "Kraj", loc.Id.ToString(), null, name);
        await db.SaveChangesAsync();
        TempData["Message"] = $"Kraj »{name}« je dodan.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRenameAsync(int id, string name)
    {
        if (!User.IsInRole(SputnikKVS.Web.Auth.Vloge.Skrbnik)) return Forbid();
        var loc = await db.Locations.FindAsync(id);
        if (loc is null || string.IsNullOrWhiteSpace(name)) return RedirectToPage();
        dnevnik.Zapisi(SputnikKVS.Web.Auth.TrenutniUporabnik.Id(User), "Kraj preimenovan", "Kraj", id.ToString(), loc.Name, name.Trim());
        loc.Name = name.Trim();
        await db.SaveChangesAsync();
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        if (!User.IsInRole(SputnikKVS.Web.Auth.Vloge.Skrbnik)) return Forbid();
        var used = await db.Events.AnyAsync(e => e.LocationId == id)
                   || await db.RideOfferStops.AnyAsync(s => s.LocationId == id)
                   || await db.RideRequests.AnyAsync(r => r.FromLocationId == id || r.ToLocationId == id);
        if (used)
        {
            TempData["Error"] = "Kraj je v uporabi in ga ni mogoče izbrisati.";
            return RedirectToPage();
        }
        var loc = await db.Locations.FindAsync(id);
        if (loc is not null)
        {
            dnevnik.Zapisi(SputnikKVS.Web.Auth.TrenutniUporabnik.Id(User), "Kraj izbrisan", "Kraj", id.ToString(), loc.Name, null);
            db.Locations.Remove(loc);
            await db.SaveChangesAsync();
        }
        return RedirectToPage();
    }
}
