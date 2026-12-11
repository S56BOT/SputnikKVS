using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SputnikKVS.Web.Auth;
using SputnikKVS.Web.Data;
using SputnikKVS.Web.Services;

namespace SputnikKVS.Web.Pages;

/// <summary>Telefon, ki ga vidijo voznik in sopotniki (privzeto iz AD).</summary>
public class ProfilModel(AppDbContext db, Dnevnik dnevnik) : PageModel
{
    public AppUser Uporabnik { get; private set; } = null!;

    [BindProperty, Phone(ErrorMessage = "Neveljavna telefonska številka."), MaxLength(50)]
    public string? Telefon { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var u = await db.Users.FindAsync(TrenutniUporabnik.Id(User));
        if (u is null) return Redirect("./");
        Uporabnik = u;
        Telefon = u.PhoneNumber;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var u = await db.Users.FindAsync(TrenutniUporabnik.Id(User));
        if (u is null) return Redirect("./");
        Uporabnik = u;
        if (!ModelState.IsValid) return Page();
        dnevnik.Zapisi(u.Id, "Sprememba telefona", "Uporabnik", u.Id, u.PhoneNumber, Telefon);
        u.PhoneNumber = string.IsNullOrWhiteSpace(Telefon) ? null : Telefon.Trim();
        await db.SaveChangesAsync();
        TempData["Message"] = "Telefon je shranjen.";
        return RedirectToPage();
    }
}
