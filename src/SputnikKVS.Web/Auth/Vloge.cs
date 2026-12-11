using System.Security.Claims;
using System.Security.Principal;
using Microsoft.AspNetCore.Authentication;

namespace SputnikKVS.Web.Auth;

/// <summary>Vloge aplikacije. Vsaka višja vloga vključuje pravice nižjih.</summary>
public static class Vloge
{
    public const string Uporabnik = "Sputnik.Uporabnik";
    public const string Skrbnik = "Sputnik.Skrbnik";

    /// <summary>Od najnižje do najvišje; ključ = ime v appsettings.json (razdelek "Vloge").</summary>
    public static readonly (string Kljuc, string Vloga, string Naziv)[] Hierarhija =
    [
        ("Uporabnik", Uporabnik, "Uporabnik"),
        ("Skrbnik", Skrbnik, "Skrbnik"),
    ];
}

public static class Politike
{
    public const string Uporaba = "Uporaba";       // dogodki, prijava na prevoz, kraji
    public const string Skrbnistvo = "Skrbnistvo"; // razpis dogodkov, ročna razporeditev, zunanji prevozi, dnevnik
}

/// <summary>
/// Ob prijavi preslika AD skupine (ali posamezne uporabnike DOMENA\ime) iz nastavitev
/// v vloge aplikacije. Primer nastavitve: "Vloge": { "Urednik": [ "KVS\\ARHIV_Uredniki" ] }.
/// </summary>
public class VlogeIzAd(IConfiguration config, ILogger<VlogeIzAd> log) : IClaimsTransformation
{
    private const string TipIdentitete = "SputnikVloge";

    public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true ||
            principal.Identities.Any(i => i.AuthenticationType is TipIdentitete or PrijavaNastavitve.Shema))
            return Task.FromResult(principal);

        var ime = principal.Identity.Name ?? "";
        var vloge = VlogeZa(config, ime, s => JeVSkupini(principal, s));
        var id = new ClaimsIdentity(TipIdentitete, ClaimTypes.Name, ClaimTypes.Role);
        id.AddClaims(vloge.Select(v => new Claim(ClaimTypes.Role, v)));

        log.LogInformation("Uporabnik {Ime}: vloga {Vloga}", ime,
            vloge.Count > 0 ? Vloge.Hierarhija[vloge.Count - 1].Naziv : "brez");

        var nov = new ClaimsPrincipal(principal.Identities);
        nov.AddIdentity(id);
        return Task.FromResult(nov);
    }

    /// <summary>
    /// Članstvo v AD skupini po imenu (DOMENA\Skupina). WindowsPrincipal.IsInRole razreši ime v SID;
    /// navaden ClaimsPrincipal.IsInRole tega ne naredi, ker Windows identiteta hrani skupine kot SID.
    /// </summary>
    /// <summary>Vloge (kumulativno do najvišje), ki jih uporabniku dajejo nastavitve "Vloge".</summary>
    public static List<string> VlogeZa(IConfiguration config, string ime, Func<string, bool> jeVSkupini)
    {
        var najvisja = -1;
        for (var i = 0; i < Vloge.Hierarhija.Length; i++)
        {
            var vnosi = config.GetSection($"Vloge:{Vloge.Hierarhija[i].Kljuc}").Get<string[]>() ?? [];
            if (vnosi.Any(v => string.Equals(v, ime, StringComparison.OrdinalIgnoreCase) || jeVSkupini(v)))
                najvisja = i;
        }
        return Vloge.Hierarhija.Take(najvisja + 1).Select(v => v.Vloga).ToList();
    }

    public const string TipSkupina = "sputnik:skupina";

    public static bool JeVSkupini(ClaimsPrincipal p, string skupina)
    {
        try
        {
            if (OperatingSystem.IsWindows() &&
                p.Identities.OfType<WindowsIdentity>().FirstOrDefault() is { } wi)
                return new WindowsPrincipal(wi).IsInRole(skupina);
            return p.IsInRole(skupina);
        }
        catch { return false; } // neznana skupina v nastavitvah ne sme ustaviti prijave
    }

    /// <summary>Imena skupin prijavljenega uporabnika (za stran /skupine).</summary>
    public static List<string> Skupine(ClaimsPrincipal p)
    {
        if (!OperatingSystem.IsWindows() ||
            p.Identities.OfType<WindowsIdentity>().FirstOrDefault() is not { Groups: { } g })
            return p.FindAll(TipSkupina).Select(c => c.Value).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        var imena = new List<string>();
        foreach (var sid in g)
        {
            try { imena.Add(sid.Translate(typeof(NTAccount)).Value); }
            catch { imena.Add(sid.Value); }
        }
        return imena.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static string NazivVloge(ClaimsPrincipal p) =>
        Vloge.Hierarhija.LastOrDefault(v => p.IsInRole(v.Vloga)).Naziv ?? "brez dostopa";
}
