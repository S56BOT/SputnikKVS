using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SputnikKVS.Web.Data;

namespace SputnikKVS.Web.Pages;

public class IndexModel(AppDbContext db) : PageModel
{
    public record Row(Event Event, Participation? Mine, int Attendees, int Unassigned);

    public List<Row> Upcoming { get; private set; } = [];
    public List<Row> Past { get; private set; } = [];

    public async Task OnGetAsync()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var now = DateTime.Now;
        var events = await db.Events.Include(e => e.Location).OrderBy(e => e.StartTime).ToListAsync();
        var mine = await db.Participations.Where(p => p.UserId == userId).ToDictionaryAsync(p => p.EventId);
        var counts = await db.Participations.GroupBy(p => p.EventId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        var unassigned = await db.RideRequests.Where(r => r.AssignedOfferId == null).GroupBy(r => r.EventId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);

        foreach (var e in events)
        {
            var row = new Row(e, mine.GetValueOrDefault(e.Id), counts.GetValueOrDefault(e.Id), unassigned.GetValueOrDefault(e.Id));
            (e.EndTime >= now ? Upcoming : Past).Add(row);
        }
        Past.Reverse();
    }
}
