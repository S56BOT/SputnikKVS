using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SputnikKVS.Web.Auth;
using SputnikKVS.Web.Data;
using SputnikKVS.Web.Services;

namespace SputnikKVS.Web.Pages;

/// <summary>Prijavno okno za način Prijava:Nacin = "Obrazec": ime in geslo domene, preverjeno v AD.</summary>
public class PrijavaModel(PrijavaNastavitve nastavitve, IServiceProvider sp, AppDbContext db, Dnevnik dnevnik, ILogger<PrijavaModel> log) : PageModel
{
    [BindProperty] public string? Uporabnik { get; set; }
    [BindProperty] public string? Geslo { get; set; }
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    public string? Napaka { get; private set; }
    public bool Odjavljen { get; private set; }

    public IActionResult OnGet(int? odjavljen)
    {
        if (!nastavitve.Obrazec) return Redirect("./");
        Odjavljen = odjavljen == 1;
        Response.Headers.CacheControl = "no-store";
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!nastavitve.Obrazec) return Redirect("./");
        var zaklep = sp.GetRequiredService<ZaklepPrijave>();
        var preverjanje = sp.GetRequiredService<IPreverjanjeGesla>();
        Uporabnik = Uporabnik?.Trim() ?? "";
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "?";
        var kljuc = Uporabnik.ToLowerInvariant() + "|" + ip;

        if (Uporabnik.Length == 0 || string.IsNullOrEmpty(Geslo))
        {
            Napaka = "Vpišite uporabniško ime in geslo.";
            return Page();
        }
        if (zaklep.Zaklenjen(kljuc))
        {
            dnevnik.Zapisi(Uporabnik, "Prijava", "Uporabnik", Uporabnik, null, $"zavrnjeno: preveč poskusov ({ip})");
            await db.SaveChangesAsync();
            Napaka = "Preveč neuspešnih poskusov. Poskusite znova čez 5 minut.";
            return Page();
        }

        RezultatPrijave? r;
        try { r = await Task.Run(() => preverjanje.Preveri(Uporabnik, Geslo)); }
        catch (Exception ex) { log.LogError(ex, "Napaka pri preverjanju gesla"); r = null; }
        if (r is null)
        {
            zaklep.Napaka(kljuc);
            dnevnik.Zapisi(Uporabnik, "Prijava", "Uporabnik", Uporabnik, null, $"neuspešna prijava ({ip})");
            await db.SaveChangesAsync();
            await Task.Delay(1000);
            Napaka = "Napačno uporabniško ime ali geslo (ali je račun zaklenjen).";
            return Page();
        }

        zaklep.Uspeh(kljuc);
        var vloge = r.Vloge ?? [];
        var id = new ClaimsIdentity(PrijavaNastavitve.Shema, ClaimTypes.Name, ClaimTypes.Role);
        id.AddClaim(new Claim(ClaimTypes.Name, r.Ime));
        id.AddClaims(vloge.Select(v => new Claim(ClaimTypes.Role, v)));
        id.AddClaims(r.Skupine.Select(s => new Claim(VlogeIzAd.TipSkupina, s)));
        await HttpContext.SignInAsync(PrijavaNastavitve.Shema, new ClaimsPrincipal(id));
        dnevnik.Zapisi(r.Ime.ToLowerInvariant(), "Prijava", "Uporabnik", r.Ime.ToLowerInvariant(), null,
            $"prijava ({ip}), vloga {(vloge.Count > 0 ? Vloge.Hierarhija[vloge.Count - 1].Naziv : "brez")}");
        await db.SaveChangesAsync();
        return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/");
    }
}
