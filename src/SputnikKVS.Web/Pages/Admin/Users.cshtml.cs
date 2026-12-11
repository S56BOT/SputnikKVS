using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SputnikKVS.Web.Data;

namespace SputnikKVS.Web.Pages.Admin;

public class UsersModel(UserManager<AppUser> users) : PageModel
{
    public record Row(AppUser User, bool IsAdmin);
    public List<Row> Rows { get; private set; } = [];

    public async Task OnGetAsync()
    {
        var admins = (await users.GetUsersInRoleAsync(Roles.Admin)).Select(u => u.Id).ToHashSet();
        Rows = (await users.Users.OrderBy(u => u.FullName).ToListAsync())
            .Select(u => new Row(u, admins.Contains(u.Id))).ToList();
    }

    public async Task<IActionResult> OnPostToggleAdminAsync(string id)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();
        if (await users.IsInRoleAsync(user, Roles.Admin))
        {
            if ((await users.GetUsersInRoleAsync(Roles.Admin)).Count <= 1)
            {
                TempData["Error"] = "Vsaj en administrator mora ostati.";
                return RedirectToPage();
            }
            await users.RemoveFromRoleAsync(user, Roles.Admin);
        }
        else
        {
            await users.AddToRoleAsync(user, Roles.Admin);
        }
        return RedirectToPage();
    }
}
