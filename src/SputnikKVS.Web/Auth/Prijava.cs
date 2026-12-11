using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Security.Claims;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace SputnikKVS.Web.Auth;

/// <summary>
/// Način prijave (appsettings "Prijava"): "Windows" = samodejna prijava z Windows računom (Kerberos/NTLM, IIS Windows Authentication);
/// "Obrazec" = prijavno okno z uporabniškim imenom in geslom domene, preverjeno v AD; vloge iz AD skupin kot pri Windows prijavi.
/// </summary>
public sealed class PrijavaNastavitve
{
    public const string Shema = "SputnikObrazec";

    public string Nacin { get; init; } = "Windows";
    /// <summary>NetBIOS ime domene za vpis brez domene (»boruth« → KVS\boruth).</summary>
    public string Domena { get; init; } = "KVS";
    /// <summary>Najdaljše trajanje prijave v urah (drseče).</summary>
    public double Ur { get; init; } = 10;
    /// <summary>Po toliko napačnih geslih za isto ime z istega računalnika se prijava za 5 minut zaklene.</summary>
    public int NajvecPoskusov { get; init; } = 5;

    /// <summary>Pri načinu Obrazec povezava »Samodejna prijava (računalnik v domeni)«: Kerberos/NTLM, nato isti piškotek. IIS: Windows Authentication vklopljen.</summary>
    public bool Windows { get; init; } = true;

    public bool SamodejnaWindows => Obrazec && !Razvoj && Windows;

    public bool Obrazec => string.Equals(Nacin, "Obrazec", StringComparison.OrdinalIgnoreCase) || Razvoj;
    /// <summary>Samo okolje Development: obrazec brez preverjanja gesla (za preizkus brez domene).</summary>
    public bool Razvoj => string.Equals(Nacin, "Razvoj", StringComparison.OrdinalIgnoreCase);

    public static PrijavaNastavitve Iz(IConfiguration c) => c.GetSection("Prijava").Get<PrijavaNastavitve>() ?? new();

    /// <summary>»boruth«, »KVS\boruth« ali »boruth@kvs.local« → (domena, ime) za LogonUser.</summary>
    public (string? Domena, string Ime) Razcleni(string vnos)
    {
        vnos = vnos.Trim();
        var i = vnos.IndexOf('\\');
        if (i > 0) return (vnos[..i], vnos[(i + 1)..]);
        if (vnos.Contains('@')) return (null, vnos);   // UPN
        return (Domena, vnos);
    }
}

public sealed record RezultatPrijave(string Ime, IReadOnlyList<string> Skupine, IReadOnlyList<string>? Vloge = null);

public interface IPreverjanjeGesla
{
    /// <summary>null = napačno ime ali geslo (ali račun zaklenjen/onemogočen).</summary>
    RezultatPrijave? Preveri(string uporabnik, string geslo);
}

/// <summary>Preverjanje gesla v domeni z LogonUser (omrežna prijava); skupine iz žetona, enako kot pri Windows prijavi.</summary>
public sealed class PreverjanjeAd(PrijavaNastavitve n, IConfiguration config, ILogger<PreverjanjeAd> log) : IPreverjanjeGesla
{
    private const int Logon32LogonNetwork = 3, Logon32ProviderDefault = 0;

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LogonUser(string ime, string? domena, string geslo, int tip, int ponudnik, out SafeAccessTokenHandle zeton);

    public RezultatPrijave? Preveri(string uporabnik, string geslo)
    {
        if (!OperatingSystem.IsWindows()) { log.LogError("Prijava z obrazcem deluje samo na Windows strežniku."); return null; }
        var (domena, ime) = n.Razcleni(uporabnik);
        if (!LogonUser(ime, domena, geslo, Logon32LogonNetwork, Logon32ProviderDefault, out var zeton))
        {
            log.LogInformation("Neuspešna prijava {Uporabnik}: Win32 napaka {Koda}", uporabnik, Marshal.GetLastWin32Error());
            return null;
        }
        using (zeton)
        using (var wi = new WindowsIdentity(zeton.DangerousGetHandle()))
        {
            var p = new ClaimsPrincipal(wi);
            var vloge = VlogeIzAd.VlogeZa(config, wi.Name, s => VlogeIzAd.JeVSkupini(p, s));
            return new RezultatPrijave(wi.Name, VlogeIzAd.Skupine(p), vloge);
        }
    }
}

/// <summary>Zaklep po preveč napačnih geslih (v pomnilniku; poleg zaklepa računa v AD).</summary>
public sealed class ZaklepPrijave(PrijavaNastavitve n)
{
    private readonly ConcurrentDictionary<string, (int Stevilo, DateTime Od)> napake = new(StringComparer.OrdinalIgnoreCase);
    private static readonly TimeSpan Okno = TimeSpan.FromMinutes(5);

    public bool Zaklenjen(params string[] kljuci) =>
        kljuci.Any(k => napake.TryGetValue(k, out var v) && v.Stevilo >= n.NajvecPoskusov && DateTime.UtcNow - v.Od < Okno);

    public void Napaka(params string[] kljuci)
    {
        foreach (var k in kljuci)
            napake.AddOrUpdate(k, _ => (1, DateTime.UtcNow), (_, v) => DateTime.UtcNow - v.Od >= Okno ? (1, DateTime.UtcNow) : (v.Stevilo + 1, v.Od));
    }

    public void Uspeh(string kljuc) => napake.TryRemove(kljuc, out _);
}

/// <summary>Samo za razvoj (Prijava:Nacin = "Razvoj", okolje Development): sprejme vsako geslo, vloge iz nastavitev "Vloge" po imenu.</summary>
public sealed class PreverjanjeRazvoj(PrijavaNastavitve n, IConfiguration config) : IPreverjanjeGesla
{
    public RezultatPrijave? Preveri(string uporabnik, string geslo)
    {
        var (domena, ime) = n.Razcleni(uporabnik);
        var polno = domena is null ? ime : $"{domena}\\{ime}";
        var vloge = VlogeIzAd.VlogeZa(config, polno, s => s.Equals($"{n.Domena}\\Domain Users", StringComparison.OrdinalIgnoreCase));
        return new RezultatPrijave(polno, [$"{n.Domena}\\Domain Users"], vloge);
    }
}
