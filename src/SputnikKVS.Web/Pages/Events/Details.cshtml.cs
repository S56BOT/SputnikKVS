using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SputnikKVS.Core;
using SputnikKVS.Web.Data;
using SputnikKVS.Web.Services;

namespace SputnikKVS.Web.Pages.Events;

public class DetailsModel(AppDbContext db, TransportService transport, Dnevnik dnevnik) : PageModel
{
    public EventOverview O { get; private set; } = null!;
    public Participation? Mine { get; private set; }
    public SelectList Locations { get; private set; } = null!;
    public string UserId => SputnikKVS.Web.Auth.TrenutniUporabnik.Id(User);
    public bool IsAdmin => User.IsInRole(SputnikKVS.Web.Auth.Vloge.Skrbnik);

    public bool RegistrationOpen =>
        DateTime.Now < (O.Event.RegistrationDeadline ?? O.Event.StartTime);

    [BindProperty] public LegForm Outbound { get; set; } = new();
    [BindProperty] public LegForm Return { get; set; } = new();

    public class ExternalInput
    {
        public Leg Leg { get; set; }
        [Required(ErrorMessage = "Vpiši ime ponudnika."), MaxLength(200)]
        public string Name { get; set; } = "";
        [MaxLength(100)]
        public string? Contact { get; set; }
        public LegForm Route { get; set; } = new() { Mode = TravelMode.Vozim, Seats = 50 };
    }

    [BindProperty] public ExternalInput External { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(int id)
    {
        if (!await LoadAsync(id)) return NotFound();
        FillMyForm();
        return Page();
    }

    public async Task<IActionResult> OnPostSaveAsync(int id)
    {
        if (!await LoadAsync(id)) return NotFound();
        if (!RegistrationOpen && !IsAdmin)
        {
            TempData["Error"] = "Rok za prijavo je potekel. Za spremembe se obrni na organizatorja.";
            return RedirectToPage(new { id });
        }

        var errors = await transport.ResolveAsync(Outbound, TransportService.Reference(O.Event, Leg.Odhod), UserId, id);
        errors.AddRange(await transport.ResolveAsync(Return, TransportService.Reference(O.Event, Leg.Povratek), UserId, id));
        errors.AddRange(TransportService.Validate(Leg.Odhod, Outbound).Concat(TransportService.Validate(Leg.Povratek, Return)));
        if (Outbound.Mode == TravelMode.Neopredeljeno && Return.Mode == TravelMode.Neopredeljeno)
            errors.Add("Izberi način prevoza vsaj za eno smer.");
        if (errors.Count > 0)
        {
            foreach (var e in errors) ModelState.AddModelError("", e);
            return Page();
        }

        await transport.SaveParticipationAsync(id, UserId, Outbound, Return, UserId);
        TempData["Message"] = "Prijava je shranjena, razporeditev je posodobljena.";
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostWithdrawAsync(int id)
    {
        if (!await LoadAsync(id)) return NotFound();
        if (!RegistrationOpen && !IsAdmin)
        {
            TempData["Error"] = "Rok za prijavo je potekel. Za odjavo se obrni na organizatorja.";
            return RedirectToPage(new { id });
        }
        await transport.WithdrawAsync(id, UserId, UserId);
        TempData["Message"] = "Odjavljen si z dogodka.";
        return RedirectToPage(new { id });
    }

    // ---------- Administrator ----------

    public async Task<IActionResult> OnPostMoveAsync(int id, int requestId, int? offerId, bool locked)
    {
        if (!IsAdmin) return Forbid();
        var error = await transport.MoveAsync(requestId, offerId is 0 ? null : offerId, locked, UserId);
        if (error is null) TempData["Message"] = "Razporeditev je spremenjena.";
        else TempData["Error"] = error;
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostUnlockAsync(int id, int requestId)
    {
        if (!IsAdmin) return Forbid();
        var req = await db.RideRequests.SingleOrDefaultAsync(r => r.Id == requestId && r.EventId == id);
        if (req is not null)
        {
            req.AssignmentLocked = false;
            dnevnik.Zapisi(UserId, "Odklep razporeditve", "Potnik", req.UserId, "zaklenjeno", "odklenjeno", id);
            await db.SaveChangesAsync();
        }
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostReplanAsync(int id, bool reset)
    {
        if (!IsAdmin) return Forbid();
        dnevnik.Zapisi(UserId, reset ? "Razporedi na novo" : "Posodobi razporeditev", "Dogodek", id.ToString(), null, null, id);
        await db.SaveChangesAsync();
        await transport.ReplanAsync(id, reset);
        TempData["Message"] = reset
            ? "Razporeditev je izračunana na novo (ročne razporeditve so ohranjene)."
            : "Razporeditev je posodobljena.";
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostAddExternalAsync(int id)
    {
        if (!IsAdmin) return Forbid();
        if (!await LoadAsync(id)) return NotFound();
        var errors = await transport.ResolveAsync(External.Route, TransportService.Reference(O.Event, External.Leg), UserId, id);
        errors.AddRange(TransportService.Validate(External.Leg, External.Route));
        if (string.IsNullOrWhiteSpace(External.Name)) errors.Add("Vpiši ime zunanjega ponudnika.");
        if (errors.Count > 0)
        {
            TempData["Error"] = string.Join(" ", errors);
            return RedirectToPage(new { id });
        }

        var offer = new RideOffer
        {
            EventId = id,
            Leg = External.Leg,
            ExternalName = External.Name.Trim(),
            ExternalContact = External.Contact,
            Seats = External.Route.Seats,
            Departure = External.Route.Departure!.Value,
            Notes = External.Route.Notes,
        };
        transport.SetStops(offer, TransportService.RouteOf(External.Route));
        db.RideOffers.Add(offer);
        await db.SaveChangesAsync();
        dnevnik.Zapisi(UserId, "Zunanji prevoz dodan", "Vozilo", offer.Id.ToString(), null,
            $"{LegText.Name(offer.Leg)}: {offer.ExternalName}, {offer.Seats} mest, {offer.Departure:d. M. HH:mm}", id);
        await db.SaveChangesAsync();
        await transport.ReplanAsync(id);
        TempData["Message"] = $"Zunanji prevoz {offer.ExternalName} ({LegText.Name(offer.Leg)}) je dodan.";
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostDeleteOfferAsync(int id, int offerId)
    {
        if (!IsAdmin) return Forbid();
        var offer = await db.RideOffers.SingleOrDefaultAsync(o => o.Id == offerId && o.EventId == id);
        if (offer is null) return NotFound();
        if (offer.DriverUserId is { } driver)
        {
            // Voznik ne vozi več: njegova smer postane neopredeljena, da se pokaže opozorilo.
            var p = await db.Participations.SingleOrDefaultAsync(x => x.EventId == id && x.UserId == driver);
            if (p is not null)
            {
                if (offer.Leg == Leg.Odhod) p.OutboundMode = TravelMode.Neopredeljeno;
                else p.ReturnMode = TravelMode.Neopredeljeno;
            }
        }
        dnevnik.Zapisi(UserId, "Vozilo odstranjeno", "Vozilo", offer.Id.ToString(),
            $"{LegText.Name(offer.Leg)}: {(offer.IsExternal ? offer.ExternalName : offer.DriverUserId)}, {offer.Seats} mest", null, id);
        await transport.DeleteOfferAsync(offer);
        await db.SaveChangesAsync();
        await transport.ReplanAsync(id);
        TempData["Message"] = "Vozilo je odstranjeno, potniki so prerazporejeni.";
        return RedirectToPage(new { id });
    }

    // ---------- Pomožno ----------

    private async Task<bool> LoadAsync(int id)
    {
        var o = await transport.GetOverviewAsync(id);
        if (o is null) return false;
        O = o;
        Mine = o.Participations.FirstOrDefault(p => p.UserId == UserId);
        Locations = new SelectList(await db.Locations.OrderBy(l => l.Name).ToListAsync(), nameof(Location.Id), nameof(Location.Name));
        return true;
    }

    private void FillMyForm()
    {
        var ev = O.Event;
        Outbound = FormFor(Leg.Odhod, Mine?.OutboundMode ?? TravelMode.Neopredeljeno);
        Return = FormFor(Leg.Povratek, Mine?.ReturnMode ?? TravelMode.Neopredeljeno);
        External = new ExternalInput
        {
            Route = new LegForm { Mode = TravelMode.Vozim, Seats = 50, EndLocationId = ev.LocationId, Departure = ev.StartTime.AddHours(-1) },
        };
        var names = Locations.ToDictionary(l => int.Parse(l.Value), l => l.Text);
        TransportService.FillDisplay(Outbound, names, TransportService.Reference(ev, Leg.Odhod));
        TransportService.FillDisplay(Return, names, TransportService.Reference(ev, Leg.Povratek));
        TransportService.FillDisplay(External.Route, names, TransportService.Reference(ev, Leg.Odhod));

        LegForm FormFor(Leg leg, TravelMode mode)
        {
            var f = new LegForm
            {
                Mode = mode,
                // Privzete vrednosti: odhod proti kraju dogodka, povratek iz kraja dogodka.
                EndLocationId = leg == Leg.Odhod ? ev.LocationId : null,
                StartLocationId = leg == Leg.Povratek ? ev.LocationId : null,
                ToLocationId = leg == Leg.Odhod ? ev.LocationId : null,
                FromLocationId = leg == Leg.Povratek ? ev.LocationId : null,
                Departure = leg == Leg.Odhod ? ev.StartTime.AddMinutes(-60) : ev.EndTime,
                PreferredTime = null,
            };
            var offer = O.Offers.FirstOrDefault(x => x.Leg == leg && x.DriverUserId == UserId);
            if (offer is not null)
            {
                var stops = offer.OrderedStops.Select(s => (int?)s.LocationId).ToList();
                f.StartLocationId = stops.First();
                f.EndLocationId = stops.Last();
                var via = stops.Skip(1).Take(stops.Count - 2).ToList();
                f.Via1LocationId = via.ElementAtOrDefault(0);
                f.Via2LocationId = via.ElementAtOrDefault(1);
                f.Via3LocationId = via.ElementAtOrDefault(2);
                f.Seats = offer.Seats;
                f.Departure = offer.Departure;
                f.Notes = offer.Notes;
            }
            var req = O.Requests.FirstOrDefault(x => x.Leg == leg && x.UserId == UserId);
            if (req is not null)
            {
                f.FromLocationId = req.FromLocationId;
                f.ToLocationId = req.ToLocationId;
                f.PreferredTime = req.PreferredTime;
                f.Notes = req.Notes;
            }
            return f;
        }
    }

    // Za prikaz
    public RideOffer? MyOffer(Leg leg) => O.Offers.FirstOrDefault(o => o.Leg == leg && o.DriverUserId == UserId);
    public RideRequest? MyRequest(Leg leg) => O.Requests.FirstOrDefault(r => r.Leg == leg && r.UserId == UserId);
    public IEnumerable<RideRequest> PassengersOf(RideOffer o) =>
        O.Requests.Where(r => r.AssignedOfferId == o.Id)
            .OrderBy(r => o.OrderedStops.ToList().FindIndex(s => s.LocationId == r.FromLocationId));
    public static string Route(RideOffer o) => string.Join(" → ", o.OrderedStops.Select(s => s.Location.Name));
    public static string Name(AppUser? u) => u is null ? "" : TransportService.DisplayName(u);
}
