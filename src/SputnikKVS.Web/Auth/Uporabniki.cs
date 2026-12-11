using System.Collections.Concurrent;
using System.Runtime.Versioning;
using System.Security.Claims;
using System.Security.Principal;
using Microsoft.EntityFrameworkCore;
using SputnikKVS.Web.Data;
using SputnikKVS.Web.Services;

namespace SputnikKVS.Web.Auth;

public static class TrenutniUporabnik
{
    /// <summary>Ključ uporabnika v bazi: ime računa z malimi črkami (KVS\boruth).</summary>
    public static string Id(ClaimsPrincipal p) => (p.Identity?.Name ?? "").ToLowerInvariant();
}

/// <summary>
/// Ob prvem zahtevku prijavljenega uporabnika (in nato največ enkrat na 10 minut) zapiše ali posodobi
/// vrstico v Users: ime in e-pošta iz AD, čas zadnje prijave. Telefon iz AD samo, če ga uporabnik še ni vpisal.
/// </summary>
public sealed class SinhronizacijaUporabnikov(ILogger<SinhronizacijaUporabnikov> log)
{
    private readonly ConcurrentDictionary<string, DateTime> zadnja = new();

    public async Task ZagotoviAsync(HttpContext http, AppDbContext db, Dnevnik dnevnik)
    {
        var id = TrenutniUporabnik.Id(http.User);
        if (id.Length == 0) return;
        if (zadnja.TryGetValue(id, out var t) && DateTime.UtcNow - t < TimeSpan.FromMinutes(10)) return;

        var u = await db.Users.FindAsync(id);
        var ad = PrijavaPiskotek.JeZunanji(http.User)
            ? new PodatkiAd(http.User.FindFirst(PrijavaPiskotek.TipPolnoIme)?.Value, http.User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value, null)
            : Poisci(http.User);
        if (u is null)
        {
            u = new AppUser { Id = id, CreatedAt = DateTime.Now, FullName = ad.Ime ?? http.User.Identity!.Name!, Email = ad.Eposta, PhoneNumber = ad.Telefon };
            db.Users.Add(u);
            dnevnik.Zapisi(id, "Prijava", "Uporabnik", id, null, "prva prijava");
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(ad.Ime)) u.FullName = ad.Ime;
            if (!string.IsNullOrWhiteSpace(ad.Eposta)) u.Email = ad.Eposta;
            if (string.IsNullOrWhiteSpace(u.PhoneNumber) && !string.IsNullOrWhiteSpace(ad.Telefon)) u.PhoneNumber = ad.Telefon;
        }
        u.LastLoginAt = DateTime.Now;
        await db.SaveChangesAsync();
        zadnja[id] = DateTime.UtcNow;
    }

    private record PodatkiAd(string? Ime, string? Eposta, string? Telefon);

    private PodatkiAd Poisci(ClaimsPrincipal p)
    {
        if (!OperatingSystem.IsWindows()) return new(null, null, null);
        try { return PoisciWindows(p); }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Branje podatkov iz AD ni uspelo za {Ime}", p.Identity?.Name);
            return new(null, null, null);
        }
    }

    [SupportedOSPlatform("windows")]
    private static PodatkiAd PoisciWindows(ClaimsPrincipal p)
    {
        using var ctx = new System.DirectoryServices.AccountManagement.PrincipalContext(
            System.DirectoryServices.AccountManagement.ContextType.Domain);
        var sid = p.Identities.OfType<WindowsIdentity>().FirstOrDefault()?.User?.Value;
        using var up = sid is not null
            ? System.DirectoryServices.AccountManagement.UserPrincipal.FindByIdentity(ctx,
                System.DirectoryServices.AccountManagement.IdentityType.Sid, sid)
            : System.DirectoryServices.AccountManagement.UserPrincipal.FindByIdentity(ctx, p.Identity!.Name);
        if (up is null) return new(null, null, null);
        string? mobilni = null;
        if (up.GetUnderlyingObject() is System.DirectoryServices.DirectoryEntry de && de.Properties.Contains("mobile"))
            mobilni = de.Properties["mobile"].Value?.ToString();
        return new(up.DisplayName, up.EmailAddress, mobilni ?? up.VoiceTelephoneNumber);
    }
}
