using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;

namespace SputnikKVS.Web.Auth;

/// <summary>Izda piškotek prijave (način Obrazec) za račun domene ali zunanjega uporabnika iz Admin KVS.</summary>
public static class PrijavaPiskotek
{
    /// <summary>Zunanji uporabnik (Admin KVS), ne račun domene.</summary>
    public const string TipZunanji = "sputnik:zunanji";
    public const string TipPolnoIme = "sputnik:ime";
    /// <summary>Admin KVS zahteva menjavo gesla (začasno geslo).</summary>
    public const string TipMenjavaGesla = "sputnik:menjava-gesla";

    public static async Task PrijaviAsync(HttpContext http, string ime, IEnumerable<string> vloge, IEnumerable<string> skupine,
        IEnumerable<Claim>? dodatno = null)
    {
        var id = new ClaimsIdentity(PrijavaNastavitve.Shema, ClaimTypes.Name, ClaimTypes.Role);
        id.AddClaim(new Claim(ClaimTypes.Name, ime));
        id.AddClaims(vloge.Select(v => new Claim(ClaimTypes.Role, v)));
        id.AddClaims(skupine.Select(s => new Claim(VlogeIzAd.TipSkupina, s)));
        if (dodatno is not null) id.AddClaims(dodatno);
        await http.SignInAsync(PrijavaNastavitve.Shema, new ClaimsPrincipal(id));
    }

    public static bool JeZunanji(ClaimsPrincipal p) => p.HasClaim(c => c.Type == TipZunanji);

    /// <summary>
    /// Vloge iz Admin KVS (vloge uporabnika na portalu SPUTNIK, npr. »Uporabnik«, »Skrbnik«) v vloge aplikacije.
    /// Uspešna prijava v Admin KVS pomeni dostop do portala, zato vsaj vloga Uporabnik. »Admin« = Skrbnik.
    /// </summary>
    public static List<string> VlogeIzAdminKvs(IEnumerable<string> vlogeAdminKvs)
    {
        var najvisja = 0;
        foreach (var v in vlogeAdminKvs.Select(x => x.Trim()))
        {
            var kljuc = v.Equals("Admin", StringComparison.OrdinalIgnoreCase) ? "Skrbnik" : v;
            var i = Array.FindIndex(Vloge.Hierarhija, h => h.Kljuc.Equals(kljuc, StringComparison.OrdinalIgnoreCase));
            if (i > najvisja) najvisja = i;
        }
        return Vloge.Hierarhija.Take(najvisja + 1).Select(h => h.Vloga).ToList();
    }

    public static bool JeLokalno(string? url) =>
        !string.IsNullOrEmpty(url) && url[0] == '/' && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'));
}
