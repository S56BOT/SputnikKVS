using System.ComponentModel.DataAnnotations;
using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using SputnikKVS.Web.Services;

namespace SputnikKVS.Web.Pages;

/// <summary>Pozabljeno geslo zunanjega uporabnika: žeton iz Admin KVS, povezavo pošlje Sputnik po e-pošti.</summary>
public class PozabljenoGesloModel(IOptions<AdminKvsSettings> adminKvs, AdminKvsClient api, Eposta eposta, IConfiguration cfg) : PageModel
{
    [BindProperty, Required(ErrorMessage = "Vpišite e-pošto."), EmailAddress(ErrorMessage = "Neveljaven e-poštni naslov.")]
    public string Eposta { get; set; } = "";
    public bool Poslano { get; private set; }
    public bool EpostaNastavljena => eposta.Nastavljeno;

    public IActionResult OnGet() => adminKvs.Value.Enabled ? Page() : Redirect("./prijava");

    public async Task<IActionResult> OnPostAsync()
    {
        if (!adminKvs.Value.Enabled || !eposta.Nastavljeno) return Redirect("./prijava");
        if (!ModelState.IsValid) return Page();
        var r = await api.RequestPasswordResetAsync(Eposta.Trim());
        if (r is not null)
        {
            // Naslov iz nastavitev (App:Url), ne iz glave Host zahtevka.
            var osnova = (cfg["App:Url"] is { Length: > 0 } u ? u : $"{Request.Scheme}://{Request.Host}{Request.PathBase}").TrimEnd('/');
            var povezava = $"{osnova}/ponastavi-geslo?code={Uri.EscapeDataString(r.Token)}&email={Uri.EscapeDataString(r.Email)}";
            await eposta.PosljiAsync(r.Email, "Ponastavitev gesla – Sputnik KVS",
                $"<p>Pozdravljeni, {WebUtility.HtmlEncode(r.DisplayName)}.</p>" +
                $"<p>Za nastavitev novega gesla kliknite <a href=\"{WebUtility.HtmlEncode(povezava)}\">to povezavo</a>. Povezava velja {r.ValidMinutes} minut.</p>" +
                "<p>Če ponastavitve niste zahtevali, sporočilo prezrite.</p>");
        }
        Poslano = true; // enak odgovor ne glede na to, ali račun obstaja
        return Page();
    }
}
