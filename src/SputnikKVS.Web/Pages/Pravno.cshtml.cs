using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SputnikKVS.Web.Auth;
using SputnikKVS.Web.Data;
using SputnikKVS.Web.Services;

namespace SputnikKVS.Web.Pages;

/// <summary>Potrditev pravnega obvestila ob prvi prijavi in ob vsaki spremembi besedila.</summary>
public class PravnoModel(AppDbContext db, Dnevnik dnevnik) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        var id = TrenutniUporabnik.Id(User);
        var u = await db.Users.FindAsync(id);
        if (u is null) return Redirect("./");
        u.PravnoPotrjeno = PravnoObvestilo.Razlicica;
        u.PravnoPotrjenoAt = DateTime.Now;
        dnevnik.Zapisi(id, "Potrditev pravnega obvestila", "Uporabnik", id, null, PravnoObvestilo.Razlicica);
        await db.SaveChangesAsync();
        return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/");
    }
}
