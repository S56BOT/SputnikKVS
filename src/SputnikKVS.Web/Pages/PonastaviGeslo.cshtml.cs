using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using SputnikKVS.Web.Services;

namespace SputnikKVS.Web.Pages;

public class PonastaviGesloModel(IOptions<AdminKvsSettings> adminKvs, AdminKvsClient api) : PageModel
{
    [BindProperty(SupportsGet = true)] public string Code { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string Email { get; set; } = "";
    [BindProperty, Required(ErrorMessage = "Vpišite geslo."), MinLength(12, ErrorMessage = "Geslo mora imeti vsaj 12 znakov.")]
    public string Geslo { get; set; } = "";
    [BindProperty, Compare(nameof(Geslo), ErrorMessage = "Gesli se ne ujemata.")]
    public string Ponovi { get; set; } = "";
    public string? Napaka { get; private set; }
    public bool Opravljeno { get; private set; }

    public IActionResult OnGet() => adminKvs.Value.Enabled ? Page() : Redirect("./prijava");

    public async Task<IActionResult> OnPostAsync()
    {
        if (!adminKvs.Value.Enabled) return Redirect("./prijava");
        if (!ModelState.IsValid) return Page();
        var err = await api.ConfirmPasswordResetAsync(Email, Code, Geslo);
        if (err is not null) { Napaka = AdminKvsClient.Message(err); return Page(); }
        Opravljeno = true;
        return Page();
    }
}
