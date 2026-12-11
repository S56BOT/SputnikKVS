using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SputnikKVS.Web.Data;

namespace SputnikKVS.Web.Pages.Locations;

public class IndexModel(AppDbContext db) : PageModel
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
        db.Locations.Add(new Location { Name = name });
        await db.SaveChangesAsync();
        TempData["Message"] = $"Kraj »{name}« je dodan.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRenameAsync(int id, string name)
    {
        if (!User.IsInRole(Roles.Admin)) return Forbid();
        var loc = await db.Locations.FindAsync(id);
        if (loc is null || string.IsNullOrWhiteSpace(name)) return RedirectToPage();
        loc.Name = name.Trim();
        await db.SaveChangesAsync();
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        if (!User.IsInRole(Roles.Admin)) return Forbid();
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
            db.Locations.Remove(loc);
            await db.SaveChangesAsync();
        }
        return RedirectToPage();
    }
}
