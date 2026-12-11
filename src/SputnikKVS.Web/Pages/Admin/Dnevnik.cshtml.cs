using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SputnikKVS.Web.Data;

namespace SputnikKVS.Web.Pages.Admin;

public class DnevnikModel(AppDbContext db) : PageModel
{
    public List<AuditLog> Zapisi { get; private set; } = [];
    public string? Iskanje { get; private set; }

    public async Task OnGetAsync(string? q, int? dogodek)
    {
        Iskanje = q;
        var poizvedba = db.AuditLogs.AsNoTracking();
        if (dogodek is not null) poizvedba = poizvedba.Where(a => a.EventId == dogodek);
        if (!string.IsNullOrWhiteSpace(q))
            poizvedba = poizvedba.Where(a => a.UserName.Contains(q) || a.Action.Contains(q) || (a.EntityId != null && a.EntityId.Contains(q)));
        Zapisi = await poizvedba.OrderByDescending(a => a.Id).Take(500).ToListAsync();
    }
}
