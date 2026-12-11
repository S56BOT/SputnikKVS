using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace SputnikKVS.Web.Services;

public class AdminKvsSettings
{
    public const string Section = "AdminKvs";
    /// <summary>Naslov Admin KVS, npr. https://adminkvs.kvs.local/. Prazno = prijava samo z računom domene.</summary>
    public string? Url { get; set; }
    /// <summary>API ključ portala SPUTNIK iz Admin KVS (Portali → Generiraj nov API ključ).</summary>
    public string? ApiKey { get; set; }
    public bool Enabled => !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrWhiteSpace(ApiKey);
}

public record AdminKvsUser(string UserName, string DisplayName, string? Email, string[] Roles, bool MustChangePassword);
public record AdminKvsLogin(AdminKvsUser? User, string? Error);
public record AdminKvsReset(string Email, string DisplayName, string Token, int ValidMinutes);

/// <summary>
/// Klient za Admin KVS: prijava, registracija in gesla ne-AD uporabnikov so centralno v Admin KVS.
/// Napaka "unavailable" pomeni, da Admin KVS ni dosegljiv.
/// </summary>
public class AdminKvsClient(HttpClient http, ILogger<AdminKvsClient> log)
{
    public const string Unavailable = "unavailable";

    private record ErrorBody(string? Error);

    public async Task<AdminKvsLogin> ValidateAsync(string userName, string password, CancellationToken ct = default)
    {
        var res = await Send(() => http.PostAsJsonAsync("api/v1/auth/validate", new { userName, password }, ct));
        if (res == null) return new(null, Unavailable);
        using (res)
        {
            if (res.IsSuccessStatusCode) return new(await res.Content.ReadFromJsonAsync<AdminKvsUser>(ct), null);
            return new(null, await ErrorOf(res, ct) ?? "invalid_credentials");
        }
    }

    /// <summary>null = registracija oddana (čaka na potrditev); "exists"; besedilo napake za uporabnika; "unavailable".</summary>
    public async Task<string?> RegisterAsync(string email, string displayName, string password, CancellationToken ct = default)
    {
        var res = await Send(() => http.PostAsJsonAsync("api/v1/users/register", new { email, displayName, password }, ct));
        if (res == null) return Unavailable;
        using (res)
        {
            if (res.StatusCode == HttpStatusCode.Created) return null;
            if (res.StatusCode == HttpStatusCode.Conflict) return "exists";
            return await ErrorOf(res, ct) ?? $"Napaka {(int)res.StatusCode}.";
        }
    }

    /// <summary>Žeton za ponastavitev (pošlje ga Sputnik po e-pošti) ali null, če računa ni ali Admin KVS ni dosegljiv.</summary>
    public async Task<AdminKvsReset?> RequestPasswordResetAsync(string email, CancellationToken ct = default)
    {
        var res = await Send(() => http.PostAsJsonAsync("api/v1/users/password-reset", new { email }, ct));
        if (res == null) return null;
        using (res)
            return res.StatusCode == HttpStatusCode.OK ? await res.Content.ReadFromJsonAsync<AdminKvsReset>(ct) : null;
    }

    public async Task<string?> ConfirmPasswordResetAsync(string email, string token, string newPassword, CancellationToken ct = default)
    {
        var res = await Send(() => http.PostAsJsonAsync("api/v1/users/password-reset/confirm", new { email, token, newPassword }, ct));
        if (res == null) return Unavailable;
        using (res) return res.IsSuccessStatusCode ? null : await ErrorOf(res, ct) ?? "invalid_token";
    }

    public async Task<string?> ChangePasswordAsync(string userName, string currentPassword, string newPassword, CancellationToken ct = default)
    {
        var res = await Send(() => http.PostAsJsonAsync("api/v1/users/change-password", new { userName, currentPassword, newPassword }, ct));
        if (res == null) return Unavailable;
        using (res) return res.IsSuccessStatusCode ? null : await ErrorOf(res, ct) ?? "invalid_credentials";
    }

    /// <summary>Besedilo za uporabnika glede na kodo napake iz Admin KVS.</summary>
    public static string Message(string? error) => error switch
    {
        "invalid_credentials" => "Napačno uporabniško ime ali geslo.",
        "locked_out" => "Račun je začasno zaklenjen zaradi preveč neuspešnih poskusov. Poskusite čez 15 minut.",
        "pending" => "Registracija še čaka na potrditev administratorja.",
        "rejected" => "Registracija je bila zavrnjena.",
        "inactive" => "Vaš račun je onemogočen.",
        "expired" => "Vaš račun je potekel.",
        "no_access" => "Nimate dostopa do Sputnik KVS. Obrnite se na skrbnika.",
        "exists" => "Uporabnik s tem e-poštnim naslovom že obstaja.",
        "invalid_token" => "Povezava ni veljavna ali je potekla.",
        Unavailable => "Prijavni strežnik (Admin KVS) trenutno ni dosegljiv. Poskusite kasneje.",
        null => "",
        _ => error
    };

    private async Task<HttpResponseMessage?> Send(Func<Task<HttpResponseMessage>> call)
    {
        try { return await call(); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            log.LogError(ex, "Admin KVS ni dosegljiv");
            return null;
        }
    }

    private static async Task<string?> ErrorOf(HttpResponseMessage res, CancellationToken ct)
    {
        try { return (await res.Content.ReadFromJsonAsync<ErrorBody>(ct))?.Error; }
        catch { return null; }
    }
}

public static class AdminKvsRegistration
{
    public static void AddAdminKvs(this IServiceCollection services, IConfiguration cfg)
    {
        services.Configure<AdminKvsSettings>(cfg.GetSection(AdminKvsSettings.Section));
        services.AddHttpClient<AdminKvsClient>((sp, c) =>
        {
            var s = sp.GetRequiredService<IOptions<AdminKvsSettings>>().Value;
            if (!s.Enabled) return;
            c.BaseAddress = new Uri(s.Url!.TrimEnd('/') + "/");
            c.DefaultRequestHeaders.Add("X-Api-Key", s.ApiKey);
            c.Timeout = TimeSpan.FromSeconds(15);
        });
    }
}
