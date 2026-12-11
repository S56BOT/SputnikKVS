using System.Net;
using System.Net.Mail;

namespace SputnikKVS.Web.Services;

public sealed class SmtpNastavitve
{
    public string? Host { get; init; }
    public int Port { get; init; } = 25;
    public bool EnableSsl { get; init; }
    public string? User { get; init; }
    public string? Password { get; init; }
    public string From { get; init; } = "sputnik@kvs.local";
    public string FromName { get; init; } = "Sputnik KVS";
    public bool Nastavljeno => !string.IsNullOrWhiteSpace(Host);
}

/// <summary>Pošiljanje e-pošte prek SMTP relaya (samo ponastavitev gesla zunanjih uporabnikov).</summary>
public sealed class Eposta(SmtpNastavitve n, ILogger<Eposta> log)
{
    public bool Nastavljeno => n.Nastavljeno;

    /// <summary>true = poslano.</summary>
    public async Task<bool> PosljiAsync(string komu, string zadeva, string html, CancellationToken ct = default)
    {
        if (!n.Nastavljeno) { log.LogWarning("Smtp:Host ni nastavljen; e-pošta za {Komu} ni poslana.", komu); return false; }
        try
        {
            using var smtp = new SmtpClient(n.Host, n.Port) { EnableSsl = n.EnableSsl };
            if (!string.IsNullOrEmpty(n.User)) smtp.Credentials = new NetworkCredential(n.User, n.Password);
            using var m = new MailMessage(new MailAddress(n.From, n.FromName), new MailAddress(komu))
            {
                Subject = zadeva, Body = html, IsBodyHtml = true,
                SubjectEncoding = System.Text.Encoding.UTF8, BodyEncoding = System.Text.Encoding.UTF8
            };
            await smtp.SendMailAsync(m, ct);
            return true;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Pošiljanje e-pošte na {Komu} ni uspelo", komu);
            return false;
        }
    }
}
