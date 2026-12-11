using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SputnikKVS.Web.Auth;
using SputnikKVS.Web.Data;
using SputnikKVS.Web.Services;

namespace SputnikKVS.Web.Pages;

/// <summary>Sprememba gesla zunanjega uporabnika (Admin KVS). Obvezna, če Admin KVS zahteva menjavo začasnega gesla.</summary>
public class GesloModel(AdminKvsClient api, AppDbContext db, Dnevnik dnevnik) : PageModel
{
    [BindProperty, Required(ErrorMessage = "Vpišite trenutno geslo.")] public string Trenutno { get; set; } = "";
    [BindProperty, Required(ErrorMessage = "Vpišite novo geslo."), MinLength(12, ErrorMessage = "Geslo mora imeti vsaj 12 znakov.")]
    public string Novo { get; set; } = "";
    [BindProperty, Compare(nameof(Novo), ErrorMessage = "Gesli se ne ujemata.")] public string Ponovi { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    public string? Napaka { get; private set; }
    public bool Zunanji => PrijavaPiskotek.JeZunanji(User);
    public bool Obvezno => User.HasClaim(c => c.Type == PrijavaPiskotek.TipMenjavaGesla);

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!Zunanji) return Page();
        if (!ModelState.IsValid) return Page();
        var err = await api.ChangePasswordAsync(User.Identity!.Name!, Trenutno, Novo);
        if (err is not null)
        {
            Napaka = err == "invalid_credentials" ? "Trenutno geslo ni pravilno." : AdminKvsClient.Message(err);
            return Page();
        }
        var id = TrenutniUporabnik.Id(User);
        dnevnik.Zapisi(id, "Sprememba gesla", "Uporabnik", id, null, "Admin KVS");
        await db.SaveChangesAsync();
        if (Obvezno)
        {
            // nov piškotek brez zahteve po menjavi gesla
            var ostalo = User.Claims.Where(c => c.Type is not (PrijavaPiskotek.TipMenjavaGesla or ClaimTypes.Name or ClaimTypes.Role or VlogeIzAd.TipSkupina));
            await PrijavaPiskotek.PrijaviAsync(HttpContext, User.Identity!.Name!,
                User.FindAll(ClaimTypes.Role).Select(c => c.Value).Distinct(), [], ostalo.Select(c => new Claim(c.Type, c.Value)).ToList());
        }
        TempData["Message"] = "Geslo je spremenjeno.";
        return LocalRedirect(PrijavaPiskotek.JeLokalno(ReturnUrl) ? ReturnUrl! : "/profil");
    }
}
