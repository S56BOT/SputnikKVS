using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SputnikKVS.Web.Data;

namespace SputnikKVS.Web.Pages.Account;

public class RegisterModel(UserManager<AppUser> users, SignInManager<AppUser> signIn) : PageModel
{
    [BindProperty, Required(ErrorMessage = "Vpiši ime in priimek."), MaxLength(100)]
    public string FullName { get; set; } = "";

    [BindProperty, Required(ErrorMessage = "Vpiši e-pošto."), EmailAddress(ErrorMessage = "Neveljaven e-naslov.")]
    public string Email { get; set; } = "";

    [BindProperty, Phone(ErrorMessage = "Neveljavna telefonska številka.")]
    public string? Phone { get; set; }

    [BindProperty, Required(ErrorMessage = "Vpiši geslo."), MinLength(8, ErrorMessage = "Geslo mora imeti vsaj 8 znakov."), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [BindProperty, Compare(nameof(Password), ErrorMessage = "Gesli se ne ujemata."), DataType(DataType.Password)]
    public string ConfirmPassword { get; set; } = "";

    public async Task<IActionResult> OnPostAsync(string? returnUrl)
    {
        if (!ModelState.IsValid) return Page();

        var user = new AppUser { UserName = Email, Email = Email, FullName = FullName.Trim(), PhoneNumber = Phone };
        var result = await users.CreateAsync(user, Password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", Translate(e));
            return Page();
        }

        // Prvi registrirani uporabnik postane administrator.
        if ((await users.GetUsersInRoleAsync(Roles.Admin)).Count == 0)
            await users.AddToRoleAsync(user, Roles.Admin);

        await signIn.SignInAsync(user, isPersistent: true);
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : "/");
    }

    private static string Translate(IdentityError e) => e.Code switch
    {
        "DuplicateUserName" or "DuplicateEmail" => "Uporabnik s to e-pošto že obstaja.",
        "PasswordTooShort" => "Geslo je prekratko.",
        "PasswordRequiresDigit" => "Geslo mora vsebovati vsaj eno številko.",
        "PasswordRequiresLower" => "Geslo mora vsebovati vsaj eno malo črko.",
        _ => e.Description,
    };
}
