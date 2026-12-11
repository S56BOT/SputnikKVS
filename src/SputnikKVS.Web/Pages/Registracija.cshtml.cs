using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using SputnikKVS.Web.Services;

namespace SputnikKVS.Web.Pages;

/// <summary>Samoregistracija zunanjega uporabnika v Admin KVS (portal SPUTNIK); potrdi jo skrbnik v Admin KVS.</summary>
public class RegistracijaModel(IOptions<AdminKvsSettings> adminKvs, AdminKvsClient api) : PageModel
{
    [BindProperty, Required(ErrorMessage = "Vpišite ime in priimek."), MaxLength(200)]
    public string Ime { get; set; } = "";
    [BindProperty, Required(ErrorMessage = "Vpišite e-pošto."), EmailAddress(ErrorMessage = "Neveljaven e-poštni naslov."), MaxLength(256)]
    public string Eposta { get; set; } = "";
    [BindProperty, Required(ErrorMessage = "Vpišite geslo."), MinLength(12, ErrorMessage = "Geslo mora imeti vsaj 12 znakov.")]
    public string Geslo { get; set; } = "";
    [BindProperty, Compare(nameof(Geslo), ErrorMessage = "Gesli se ne ujemata.")]
    public string Ponovi { get; set; } = "";

    public string? Napaka { get; private set; }
    public bool Oddano { get; private set; }

    public IActionResult OnGet() => adminKvs.Value.Enabled ? Page() : Redirect("./prijava");

    public async Task<IActionResult> OnPostAsync()
    {
        if (!adminKvs.Value.Enabled) return Redirect("./prijava");
        if (!ModelState.IsValid) return Page();
        var err = await api.RegisterAsync(Eposta.Trim(), Ime.Trim(), Geslo);
        if (err is not null) { Napaka = AdminKvsClient.Message(err); return Page(); }
        Oddano = true;
        return Page();
    }
}
