using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SputnikKVS.Web.Data;
using SputnikKVS.Web.Services;

namespace SputnikKVS.Web.Pages.Admin;

public class EventEditModel(AppDbContext db, TransportService transport, Dnevnik dnevnik) : PageModel
{
    public class Input
    {
        [Required(ErrorMessage = "Vpiši ime dogodka."), MaxLength(200)]
        public string Name { get; set; } = "";
        [MaxLength(4000)]
        public string? Description { get; set; }
        [Required(ErrorMessage = "Izberi kraj dogodka.")]
        public int? LocationId { get; set; }
        [Required(ErrorMessage = "Vpiši začetek.")]
        public DateTime? StartTime { get; set; }
        [Required(ErrorMessage = "Vpiši konec.")]
        public DateTime? EndTime { get; set; }
        public DateTime? RegistrationDeadline { get; set; }
        [Range(0, 600, ErrorMessage = "Toleranca mora biti med 0 in 600 minut.")]
        public int TimeToleranceMinutes { get; set; } = 60;
    }

    [BindProperty] public Input Form { get; set; } = new();
    public int? Id { get; private set; }
    public SelectList Locations { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        Id = id;
        if (id is not null)
        {
            var e = await db.Events.FindAsync(id);
            if (e is null) return NotFound();
            Form = new Input
            {
                Name = e.Name, Description = e.Description, LocationId = e.LocationId, StartTime = e.StartTime,
                EndTime = e.EndTime, RegistrationDeadline = e.RegistrationDeadline, TimeToleranceMinutes = e.TimeToleranceMinutes,
            };
        }
        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id)
    {
        Id = id;
        if (Form.StartTime >= Form.EndTime) ModelState.AddModelError("", "Konec mora biti po začetku.");
        if (!ModelState.IsValid)
        {
            await LoadAsync();
            return Page();
        }

        Event e;
        if (id is null)
        {
            e = new Event();
            db.Events.Add(e);
        }
        else
        {
            e = await db.Events.FindAsync(id) ?? throw new InvalidOperationException();
        }
        var staro = id is null ? null : Opis(e);
        e.Name = Form.Name.Trim();
        e.Description = Form.Description;
        e.LocationId = Form.LocationId!.Value;
        e.StartTime = Form.StartTime!.Value;
        e.EndTime = Form.EndTime!.Value;
        e.RegistrationDeadline = Form.RegistrationDeadline;
        e.TimeToleranceMinutes = Form.TimeToleranceMinutes;
        await db.SaveChangesAsync();
        dnevnik.Zapisi(SputnikKVS.Web.Auth.TrenutniUporabnik.Id(User), id is null ? "Dogodek razpisan" : "Dogodek spremenjen",
            "Dogodek", e.Id.ToString(), staro, Opis(e), e.Id);
        await db.SaveChangesAsync();
        if (id is not null) await transport.ReplanAsync(e.Id);

        TempData["Message"] = "Dogodek je shranjen.";
        return RedirectToPage("/Events/Details", new { id = e.Id });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        var e = await db.Events.FindAsync(id);
        if (e is null) return NotFound();
        // Ročno počisti razporeditve, ker SQL Server ne dovoli več kaskadnih poti.
        await db.RideRequests.Where(r => r.EventId == id).ExecuteUpdateAsync(s => s.SetProperty(r => r.AssignedOfferId, (int?)null));
        dnevnik.Zapisi(SputnikKVS.Web.Auth.TrenutniUporabnik.Id(User), "Dogodek izbrisan", "Dogodek", id.ToString(), Opis(e), null, id);
        db.Events.Remove(e);
        await db.SaveChangesAsync();
        TempData["Message"] = "Dogodek je izbrisan.";
        return RedirectToPage("/Index");
    }

    private static string Opis(Event e) =>
        $"{e.Name}; kraj {e.LocationId}; {e.StartTime:d. M. yyyy HH:mm}–{e.EndTime:d. M. HH:mm}; rok {e.RegistrationDeadline:d. M. HH:mm}; toleranca {e.TimeToleranceMinutes} min";

    private async Task LoadAsync() =>
        Locations = new SelectList(await db.Locations.OrderBy(l => l.Name).ToListAsync(), nameof(Location.Id), nameof(Location.Name));
}
