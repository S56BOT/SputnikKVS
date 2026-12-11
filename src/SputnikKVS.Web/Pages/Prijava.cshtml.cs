using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using SputnikKVS.Web.Auth;
using SputnikKVS.Web.Data;
using SputnikKVS.Web.Services;

namespace SputnikKVS.Web.Pages;

/// <summary>
/// Prijavno okno (Prijava:Nacin = "Obrazec"): račun domene (ime ali KVS\ime, preverjeno v AD)
/// ali zunanji uporabnik (e-pošta ali uporabniško ime iz Admin KVS, kot v Tržnici).
/// </summary>
public class PrijavaModel(PrijavaNastavitve nastavitve, IOptions<AdminKvsSettings> adminKvs, IServiceProvider sp,
    AppDbContext db, Dnevnik dnevnik, ILogger<PrijavaModel> log) : PageModel
{
    private const string NapacnoGeslo = "Napačno uporabniško ime ali geslo (ali je račun zaklenjen).";

    [BindProperty] public string? Uporabnik { get; set; }
    [BindProperty] public string? Geslo { get; set; }
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    public string? Napaka { get; private set; }
    public string? Info { get; private set; }
    public bool Zunanji => adminKvs.Value.Enabled;
    public bool Windows => nastavitve.SamodejnaWindows;

    public IActionResult OnGet(int? odjavljen, string? napaka)
    {
        if (!nastavitve.Obrazec) return Redirect("./");
        if (odjavljen == 1) Info = "Odjavljeni ste.";
        if (napaka == "windows") Napaka = "Samodejna prijava z Windows računom ni uspela. Vpišite ime in geslo.";
        Response.Headers.CacheControl = "no-store";
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!nastavitve.Obrazec) return Redirect("./");
        var zaklep = sp.GetRequiredService<ZaklepPrijave>();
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

        // »ime« ali »KVS\ime« = AD (nato Admin KVS); e-pošta = Admin KVS (nato AD, UPN ime@kvs.local).
        var jeEposta = Uporabnik.Contains('@') && !Uporabnik.Contains('\\');
        string? cilj = null, napaka = null;
        if (Zunanji && jeEposta) (cilj, napaka) = await PrijavaAdminKvs(ip);
        if (cilj is null && napaka is null or "invalid_credentials" or AdminKvsClient.Unavailable)
        {
            var (c, n) = await PrijavaAd(ip);
            if (c is not null || napaka is null) (cilj, napaka) = (c, n);
        }
        if (cilj is null && Zunanji && !jeEposta && !Uporabnik.Contains('\\') && napaka == "invalid_credentials")
        {
            (cilj, napaka) = await PrijavaAdminKvs(ip);
            if (napaka == AdminKvsClient.Unavailable) napaka = "invalid_credentials"; // račun domene z napačnim geslom
        }

        if (cilj is null)
        {
            if (napaka is "invalid_credentials" or null)
            {
                zaklep.Napaka(kljuc);
                dnevnik.Zapisi(Uporabnik, "Prijava", "Uporabnik", Uporabnik, null, $"neuspešna prijava ({ip})");
                await db.SaveChangesAsync();
                await Task.Delay(1000);
                Napaka = NapacnoGeslo;
            }
            else
            {
                dnevnik.Zapisi(Uporabnik, "Prijava", "Uporabnik", Uporabnik, null, $"zavrnjeno: {napaka} ({ip})");
                await db.SaveChangesAsync();
                Napaka = AdminKvsClient.Message(napaka);
            }
            return Page();
        }
        zaklep.Uspeh(kljuc);
        return LocalRedirect(cilj);
    }

    private string Naprej => PrijavaPiskotek.JeLokalno(ReturnUrl) ? ReturnUrl! : "/";

    private async Task<(string? Cilj, string? Napaka)> PrijavaAd(string ip)
    {
        RezultatPrijave? r;
        try { r = await Task.Run(() => sp.GetRequiredService<IPreverjanjeGesla>().Preveri(Uporabnik!, Geslo!)); }
        catch (Exception ex) { log.LogError(ex, "Napaka pri preverjanju gesla"); r = null; }
        if (r is null) return (null, "invalid_credentials");

        var vloge = r.Vloge ?? [];
        await PrijavaPiskotek.PrijaviAsync(HttpContext, r.Ime, vloge, r.Skupine);
        dnevnik.Zapisi(r.Ime.ToLowerInvariant(), "Prijava", "Uporabnik", r.Ime.ToLowerInvariant(), null,
            $"prijava AD ({ip}), vloga {(vloge.Count > 0 ? Vloge.Hierarhija[vloge.Count - 1].Naziv : "brez")}");
        await db.SaveChangesAsync();
        return (Naprej, null);
    }

    private async Task<(string? Cilj, string? Napaka)> PrijavaAdminKvs(string ip)
    {
        var r = await sp.GetRequiredService<AdminKvsClient>().ValidateAsync(Uporabnik!, Geslo!);
        if (r.User is null) return (null, r.Error ?? "invalid_credentials");

        var u = r.User;
        var ime = u.UserName.Trim();
        var vloge = PrijavaPiskotek.VlogeIzAdminKvs(u.Roles);
        var dodatno = new List<Claim>
        {
            new(PrijavaPiskotek.TipZunanji, "1"),
            new(PrijavaPiskotek.TipPolnoIme, string.IsNullOrWhiteSpace(u.DisplayName) ? ime : u.DisplayName.Trim()),
        };
        if (!string.IsNullOrWhiteSpace(u.Email)) dodatno.Add(new(ClaimTypes.Email, u.Email.Trim()));
        if (u.MustChangePassword) dodatno.Add(new(PrijavaPiskotek.TipMenjavaGesla, "1"));
        await PrijavaPiskotek.PrijaviAsync(HttpContext, ime, vloge, [], dodatno);
        dnevnik.Zapisi(ime.ToLowerInvariant(), "Prijava", "Uporabnik", ime.ToLowerInvariant(), null,
            $"prijava Admin KVS ({ip}), vloga {Vloge.Hierarhija[vloge.Count - 1].Naziv}");
        await db.SaveChangesAsync();
        return (u.MustChangePassword ? "/geslo?ReturnUrl=" + Uri.EscapeDataString(Naprej) : Naprej, null);
    }
}
