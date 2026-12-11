using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SputnikKVS.Web.Data;

namespace SputnikKVS.Web.Pages.Account;

public class LoginModel(SignInManager<AppUser> signIn) : PageModel
{
    [BindProperty, Required(ErrorMessage = "Vpiši e-pošto."), EmailAddress(ErrorMessage = "Neveljaven e-naslov.")]
    public string Email { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Vpiši geslo."), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [BindProperty]
    public bool RememberMe { get; set; } = true;

    public async Task<IActionResult> OnPostAsync(string? returnUrl)
    {
        if (!ModelState.IsValid) return Page();
        var result = await signIn.PasswordSignInAsync(Email, Password, RememberMe, lockoutOnFailure: true);
        if (result.Succeeded) return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : "/");
        ModelState.AddModelError("", result.IsLockedOut
            ? "Račun je začasno zaklenjen zaradi preveč neuspešnih poskusov."
            : "Napačna e-pošta ali geslo.");
        return Page();
    }
}
