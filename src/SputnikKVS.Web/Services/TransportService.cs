using Microsoft.EntityFrameworkCore;
using SputnikKVS.Core;
using SputnikKVS.Core.Planning;
using SputnikKVS.Web.Data;

namespace SputnikKVS.Web.Services;

/// <summary>Podatki obrazca za eno smer.</summary>
public class LegForm
{
    public TravelMode Mode { get; set; }

    // Vozim
    public int? StartLocationId { get; set; }
    public int? Via1LocationId { get; set; }
    public int? Via2LocationId { get; set; }
    public int? Via3LocationId { get; set; }
    public int? EndLocationId { get; set; }
    public int Seats { get; set; } = 3;
    public DateTime? Departure { get; set; }

    // Potrebujem
    public int? FromLocationId { get; set; }
    public int? ToLocationId { get; set; }
    public DateTime? PreferredTime { get; set; }

    public string? Notes { get; set; }

    // Obrazec: kraji kot besedilo (izbira s seznama ali ročni vpis; nov kraj se doda),
    // ura brez datuma (datum neobvezen; privzeto dan dogodka). Pretvorba: TransportService.ResolveAsync.
    public string? StartLocationName { get; set; }
    public string? Via1LocationName { get; set; }
    public string? Via2LocationName { get; set; }
    public string? Via3LocationName { get; set; }
    public string? EndLocationName { get; set; }
    public string? FromLocationName { get; set; }
    public string? ToLocationName { get; set; }
    public TimeOnly? DepartureClock { get; set; }
    public DateOnly? DepartureDate { get; set; }
    public TimeOnly? PreferredClock { get; set; }
    public DateOnly? PreferredDate { get; set; }
}

public class EventOverview
{
    public required Event Event { get; init; }
    public required List<RideOffer> Offers { get; init; }
    public required List<RideRequest> Requests { get; init; }
    public required List<Participation> Participations { get; init; }
    public required IReadOnlyList<PlanWarning> Warnings { get; init; }

    public IEnumerable<RideOffer> OffersFor(Leg leg) => Offers.Where(o => o.Leg == leg).OrderBy(o => o.Departure);
    public IEnumerable<RideRequest> RequestsFor(Leg leg) => Requests.Where(r => r.Leg == leg);
    public IEnumerable<RideRequest> Unassigned(Leg leg) => RequestsFor(leg).Where(r => r.AssignedOfferId is null);
    public int SeatsOffered(Leg leg) => OffersFor(leg).Sum(o => o.Seats);
    public int Critical => Warnings.Count(w => w.Severity == Severity.Kriticno);
}

public class TransportService(AppDbContext db, Dnevnik dnevnik)
{
    private static readonly SemaphoreSlim PlanLock = new(1, 1);

    public static IEnumerable<int> RouteOf(LegForm f) =>
        new[] { f.StartLocationId, f.Via1LocationId, f.Via2LocationId, f.Via3LocationId, f.EndLocationId }
            .Where(x => x.HasValue).Select(x => x!.Value);

    /// <summary>Primerjalni čas smeri: začetek dogodka za odhod, konec za povratek.</summary>
    public static DateTime Reference(Event e, Leg leg) => leg == Leg.Odhod ? e.StartTime : e.EndTime;

    /// <summary>
    /// Ura brez datuma: dan (prejšnji, isti ali naslednji dan dogodka), pri katerem je čas najbližje začetku
    /// (odhod) oziroma koncu (povratek) dogodka. Npr. dogodek ob 0.30, odhod 23.00 = prejšnji dan.
    /// </summary>
    public static DateTime? Combine(DateOnly? date, TimeOnly? clock, DateTime reference)
    {
        if (clock is null) return null;
        if (date is { } d) return d.ToDateTime(clock.Value);
        var day = DateOnly.FromDateTime(reference);
        return new[] { day.AddDays(-1), day, day.AddDays(1) }
            .Select(x => x.ToDateTime(clock.Value))
            .MinBy(t => Math.Abs((t - reference).Ticks));
    }

    /// <summary>Datum se prikaže samo, če ga ura sama ne določa.</summary>
    private static (TimeOnly?, DateOnly?) Split(DateTime? t, DateTime reference)
    {
        if (t is not { } v) return (null, null);
        var clock = TimeOnly.FromDateTime(v);
        return (clock, Combine(null, clock, reference) == v ? null : DateOnly.FromDateTime(v));
    }

    /// <summary>Iz Id-jev in časov napolni besedilna polja obrazca (prikaz).</summary>
    public static void FillDisplay(LegForm f, IReadOnlyDictionary<int, string> names, DateTime reference)
    {
        string? N(int? id) => id is { } i && names.TryGetValue(i, out var n) ? n : null;
        f.StartLocationName = N(f.StartLocationId);
        f.Via1LocationName = N(f.Via1LocationId);
        f.Via2LocationName = N(f.Via2LocationId);
        f.Via3LocationName = N(f.Via3LocationId);
        f.EndLocationName = N(f.EndLocationId);
        f.FromLocationName = N(f.FromLocationId);
        f.ToLocationName = N(f.ToLocationId);
        (f.DepartureClock, f.DepartureDate) = Split(f.Departure, reference);
        (f.PreferredClock, f.PreferredDate) = Split(f.PreferredTime, reference);
    }

    public static string NormalizeName(string? name) =>
        string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Besedilna polja obrazca v Id-je krajev in čase. Kraj, ki ga še ni, se doda (zapis v dnevnik).
    /// Vrne napake (predolgo ime).
    /// </summary>
    public async Task<List<string>> ResolveAsync(LegForm f, DateTime reference, string actor, int? eventId)
    {
        var errors = new List<string>();
        var all = await db.Locations.ToListAsync();
        async Task<int?> Id(string? name)
        {
            var n = NormalizeName(name);
            if (n.Length == 0) return null;
            if (n.Length > 100) { errors.Add($"Ime kraja »{n[..30]}…« je predolgo (največ 100 znakov)."); return null; }
            var hit = all.FirstOrDefault(l => string.Equals(l.Name, n, StringComparison.CurrentCultureIgnoreCase));
            if (hit is not null) return hit.Id;
            var loc = new Location { Name = char.ToUpper(n[0], System.Globalization.CultureInfo.CurrentCulture) + n[1..] };
            db.Locations.Add(loc);
            await db.SaveChangesAsync();
            all.Add(loc);
            dnevnik.Zapisi(actor, "Kraj dodan", "Kraj", loc.Id.ToString(), null, loc.Name, eventId);
            await db.SaveChangesAsync();
            return loc.Id;
        }
        f.StartLocationId = await Id(f.StartLocationName);
        f.Via1LocationId = await Id(f.Via1LocationName);
        f.Via2LocationId = await Id(f.Via2LocationName);
        f.Via3LocationId = await Id(f.Via3LocationName);
        f.EndLocationId = await Id(f.EndLocationName);
        f.FromLocationId = await Id(f.FromLocationName);
        f.ToLocationId = await Id(f.ToLocationName);
        f.Departure = Combine(f.DepartureDate, f.DepartureClock, reference);
        f.PreferredTime = Combine(f.PreferredDate, f.PreferredClock, reference);
        return errors;
    }

    /// <summary>Preveri obrazec za eno smer in vrne napake (prazno = v redu).</summary>
    public static List<string> Validate(Leg leg, LegForm f)
    {
        var errors = new List<string>();
        var prefix = LegText.Title(leg) + ": ";
        switch (f.Mode)
        {
            case TravelMode.Vozim:
                if (f.StartLocationId is null || f.EndLocationId is null)
                    errors.Add(prefix + "vpiši ali izberi začetni kraj in cilj.");
                var route = RouteOf(f).ToList();
                if (route.Count != route.Distinct().Count())
                    errors.Add(prefix + "kraji na poti se ne smejo ponavljati.");
                if (f.Seats is < 1 or > 100)
                    errors.Add(prefix + "število prostih mest mora biti med 1 in 100.");
                if (f.Departure is null)
                    errors.Add(prefix + "vpiši uro odhoda.");
                break;
            case TravelMode.Potrebujem:
                if (f.FromLocationId is null || f.ToLocationId is null)
                    errors.Add(prefix + "vpiši ali izberi kraj vstopa in izstopa.");
                else if (f.FromLocationId == f.ToLocationId)
                    errors.Add(prefix + "kraj vstopa in izstopa morata biti različna.");
                break;
        }
        return errors;
    }

    /// <summary>Besedilni opis prijave uporabnika za dnevnik sprememb.</summary>
    public async Task<string?> OpisPrijaveAsync(int eventId, string userId)
    {
        var p = await db.Participations.AsNoTracking().SingleOrDefaultAsync(x => x.EventId == eventId && x.UserId == userId);
        if (p is null) return null;
        var names = await db.Locations.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name);
        var parts = new List<string>();
        foreach (var leg in new[] { Leg.Odhod, Leg.Povratek })
        {
            var mode = p.Mode(leg);
            var text = $"{LegText.Title(leg)}: {mode.ToString().ToLower()}";
            if (mode == TravelMode.Vozim)
            {
                var o = await db.RideOffers.AsNoTracking().Include(x => x.Stops)
                    .SingleOrDefaultAsync(x => x.EventId == eventId && x.Leg == leg && x.DriverUserId == userId);
                if (o is not null)
                    text += $" {string.Join("→", o.OrderedStops.Select(st => names.GetValueOrDefault(st.LocationId)))}, {o.Departure:d. M. HH:mm}, {o.Seats} mest";
            }
            else if (mode == TravelMode.Potrebujem)
            {
                var r = await db.RideRequests.AsNoTracking()
                    .SingleOrDefaultAsync(x => x.EventId == eventId && x.Leg == leg && x.UserId == userId);
                if (r is not null)
                    text += $" {names.GetValueOrDefault(r.FromLocationId)}→{names.GetValueOrDefault(r.ToLocationId)}{(r.PreferredTime is { } t ? $", ob {t:HH:mm}" : "")}";
            }
            parts.Add(text);
        }
        return string.Join("; ", parts);
    }

    public async Task SaveParticipationAsync(int eventId, string userId, LegForm outbound, LegForm ret, string actor)
    {
        var staro = await OpisPrijaveAsync(eventId, userId);
        var participation = await db.Participations.SingleOrDefaultAsync(p => p.EventId == eventId && p.UserId == userId);
        if (participation is null)
        {
            participation = new Participation { EventId = eventId, UserId = userId };
            db.Participations.Add(participation);
        }
        participation.OutboundMode = outbound.Mode;
        participation.ReturnMode = ret.Mode;

        await ApplyLegAsync(eventId, userId, Leg.Odhod, outbound);
        await ApplyLegAsync(eventId, userId, Leg.Povratek, ret);
        await db.SaveChangesAsync();
        dnevnik.Zapisi(actor, staro is null ? "Prijava na dogodek" : "Sprememba prijave", "Udelezba", userId, staro,
            await OpisPrijaveAsync(eventId, userId), eventId);
        await db.SaveChangesAsync();
        await ReplanAsync(eventId);
    }

    public async Task WithdrawAsync(int eventId, string userId, string actor)
    {
        dnevnik.Zapisi(actor, "Odjava z dogodka", "Udelezba", userId, await OpisPrijaveAsync(eventId, userId), null, eventId);
        var p = await db.Participations.SingleOrDefaultAsync(x => x.EventId == eventId && x.UserId == userId);
        foreach (var leg in new[] { Leg.Odhod, Leg.Povratek })
        {
            await RemoveOfferAsync(eventId, userId, leg);
            await RemoveRequestAsync(eventId, userId, leg);
        }
        if (p is not null) db.Participations.Remove(p);
        await db.SaveChangesAsync();
        await ReplanAsync(eventId);
    }

    private async Task ApplyLegAsync(int eventId, string userId, Leg leg, LegForm f)
    {
        if (f.Mode != TravelMode.Vozim) await RemoveOfferAsync(eventId, userId, leg);
        if (f.Mode != TravelMode.Potrebujem) await RemoveRequestAsync(eventId, userId, leg);

        if (f.Mode == TravelMode.Vozim)
        {
            var offer = await db.RideOffers.Include(o => o.Stops)
                .SingleOrDefaultAsync(o => o.EventId == eventId && o.Leg == leg && o.DriverUserId == userId);
            if (offer is null)
            {
                offer = new RideOffer { EventId = eventId, Leg = leg, DriverUserId = userId };
                db.RideOffers.Add(offer);
            }
            offer.Seats = f.Seats;
            offer.Departure = f.Departure!.Value;
            offer.Notes = f.Notes;
            SetStops(offer, RouteOf(f));
        }
        else if (f.Mode == TravelMode.Potrebujem)
        {
            var req = await db.RideRequests
                .SingleOrDefaultAsync(r => r.EventId == eventId && r.Leg == leg && r.UserId == userId);
            if (req is null)
            {
                req = new RideRequest { EventId = eventId, Leg = leg, UserId = userId };
                db.RideRequests.Add(req);
            }
            if (req.FromLocationId != f.FromLocationId || req.ToLocationId != f.ToLocationId || req.PreferredTime != f.PreferredTime)
                req.AssignmentLocked = false; // spremenjena potreba: ročna razporeditev ne velja več
            req.FromLocationId = f.FromLocationId!.Value;
            req.ToLocationId = f.ToLocationId!.Value;
            req.PreferredTime = f.PreferredTime;
            req.Notes = f.Notes;
        }
    }

    public void SetStops(RideOffer offer, IEnumerable<int> route)
    {
        db.RideOfferStops.RemoveRange(offer.Stops);
        offer.Stops.Clear();
        var order = 0;
        foreach (var loc in route)
            offer.Stops.Add(new RideOfferStop { Order = order++, LocationId = loc });
    }

    private async Task RemoveOfferAsync(int eventId, string userId, Leg leg)
    {
        var offer = await db.RideOffers
            .SingleOrDefaultAsync(o => o.EventId == eventId && o.Leg == leg && o.DriverUserId == userId);
        if (offer is not null) await DeleteOfferAsync(offer);
    }

    public async Task DeleteOfferAsync(RideOffer offer)
    {
        var passengers = await db.RideRequests.Where(r => r.AssignedOfferId == offer.Id).ToListAsync();
        foreach (var r in passengers)
        {
            r.AssignedOfferId = null;
            r.AssignmentLocked = false;
        }
        db.RideOffers.Remove(offer);
    }

    private async Task RemoveRequestAsync(int eventId, string userId, Leg leg)
    {
        var req = await db.RideRequests
            .SingleOrDefaultAsync(r => r.EventId == eventId && r.Leg == leg && r.UserId == userId);
        if (req is not null) db.RideRequests.Remove(req);
    }

    /// <summary>
    /// Ponovno razporedi potnike za oba smeri. Najprej odhod, nato povratek, kjer imajo prednost vozila
    /// istega voznika, s katerim je potnik prišel.
    /// </summary>
    /// <param name="reset">Če je true, se nezaklenjene razporeditve zavržejo in računajo na novo.</param>
    public async Task ReplanAsync(int eventId, bool reset = false)
    {
        await PlanLock.WaitAsync();
        try
        {
            var ev = await db.Events.SingleAsync(e => e.Id == eventId);
            var offers = await db.RideOffers.Include(o => o.Stops).Where(o => o.EventId == eventId).ToListAsync();
            var requests = await db.RideRequests.Where(r => r.EventId == eventId).ToListAsync();
            var planner = new RidePlanner(TimeSpan.FromMinutes(ev.TimeToleranceMinutes));

            var outResult = PlanLeg(planner, Leg.Odhod, offers, requests, reset, preferred: null);

            // Prednost pri povratku: isti voznik / isti zunanji ponudnik kot pri odhodu.
            var offerById = offers.ToDictionary(o => o.Id);
            var preferred = new Dictionary<int, IReadOnlySet<int>>();
            foreach (var rr in requests.Where(r => r.Leg == Leg.Povratek))
            {
                var outReq = requests.FirstOrDefault(r => r.Leg == Leg.Odhod && r.UserId == rr.UserId);
                if (outReq is null || outResult.OfferFor(outReq.Id) is not { } outOfferId) continue;
                var outOffer = offerById[outOfferId];
                var same = offers.Where(o => o.Leg == Leg.Povratek && (outOffer.IsExternal
                        ? o.IsExternal && o.ExternalName == outOffer.ExternalName
                        : o.DriverUserId == outOffer.DriverUserId))
                    .Select(o => o.Id).ToHashSet();
                if (same.Count > 0) preferred[rr.Id] = same;
            }
            PlanLeg(planner, Leg.Povratek, offers, requests, reset, preferred);

            await db.SaveChangesAsync();
        }
        finally
        {
            PlanLock.Release();
        }
    }

    private static PlanResult PlanLeg(RidePlanner planner, Leg leg, List<RideOffer> offers, List<RideRequest> requests,
        bool reset, IReadOnlyDictionary<int, IReadOnlySet<int>>? preferred)
    {
        var legOffers = offers.Where(o => o.Leg == leg).Select(ToPlan).ToList();
        var legRequests = requests.Where(r => r.Leg == leg).ToList();
        var planRequests = legRequests.Select(r => new PlanRequest(r.Id, r.FromLocationId, r.ToLocationId, r.PreferredTime,
            preferred != null && preferred.TryGetValue(r.Id, out var p) ? p : null)).ToList();
        var existing = legRequests
            .Where(r => r.AssignedOfferId is not null && (!reset || r.AssignmentLocked))
            .Select(r => new ExistingAssignment(r.Id, r.AssignedOfferId!.Value, r.AssignmentLocked))
            .ToList();

        var result = planner.Plan(legOffers, planRequests, existing);

        foreach (var r in legRequests)
        {
            var a = result.Assignments.FirstOrDefault(x => x.RequestId == r.Id);
            r.AssignedOfferId = a?.OfferId;
            r.AssignmentLocked = a?.Locked ?? false;
        }
        return result;
    }

    /// <summary>Ročni premik potnika (administrator). Vrne napako ali null.</summary>
    public async Task<string?> MoveAsync(int requestId, int? offerId, bool locked, string actor)
    {
        var req = await db.RideRequests.SingleOrDefaultAsync(r => r.Id == requestId);
        if (req is null) return "Potnik ne obstaja.";
        var prej = req.AssignedOfferId?.ToString() ?? "brez vozila";
        if (offerId is null)
        {
            dnevnik.Zapisi(actor, "Ročna razporeditev", "Potnik", req.UserId, $"{LegText.Name(req.Leg)}: vozilo {prej}", "brez vozila", req.EventId);
            req.AssignedOfferId = null;
            req.AssignmentLocked = false;
            await db.SaveChangesAsync();
            await ReplanAsync(req.EventId);
            return null;
        }

        var offer = await db.RideOffers.Include(o => o.Stops)
            .SingleOrDefaultAsync(o => o.Id == offerId && o.EventId == req.EventId && o.Leg == req.Leg);
        if (offer is null) return "Vozilo ne obstaja ali je za drugo smer.";
        var plan = ToPlan(offer);
        if (RidePlanner.RouteSpan(plan, req.FromLocationId, req.ToLocationId) is not { } span)
            return "Vozilo ne pelje po relaciji tega potnika.";

        var others = await db.RideRequests
            .Where(r => r.AssignedOfferId == offer.Id && r.Id != req.Id).ToListAsync();
        for (var seg = span.From; seg < span.To; seg++)
        {
            var load = others.Count(o => RidePlanner.RouteSpan(plan, o.FromLocationId, o.ToLocationId) is { } s
                                         && s.From <= seg && seg < s.To);
            if (load >= offer.Seats) return "V vozilu ni prostega mesta na tem delu poti.";
        }

        req.AssignedOfferId = offer.Id;
        req.AssignmentLocked = locked;
        dnevnik.Zapisi(actor, "Ročna razporeditev", "Potnik", req.UserId, $"{LegText.Name(req.Leg)}: vozilo {prej}",
            $"vozilo {offer.Id}{(locked ? " (zaklenjeno)" : "")}", req.EventId);
        await db.SaveChangesAsync();
        await ReplanAsync(req.EventId);
        return null;
    }

    public static PlanOffer ToPlan(RideOffer o) =>
        new(o.Id, o.OrderedStops.Select(s => s.LocationId).ToList(), o.Seats, o.Departure);

    public async Task<EventOverview?> GetOverviewAsync(int eventId)
    {
        var ev = await db.Events.Include(e => e.Location).SingleOrDefaultAsync(e => e.Id == eventId);
        if (ev is null) return null;

        var offers = await db.RideOffers.Where(o => o.EventId == eventId)
            .Include(o => o.Driver)
            .Include(o => o.Stops).ThenInclude(s => s.Location)
            .AsSplitQuery().ToListAsync();
        var requests = await db.RideRequests.Where(r => r.EventId == eventId)
            .Include(r => r.User).Include(r => r.FromLocation).Include(r => r.ToLocation)
            .ToListAsync();
        var participations = await db.Participations.Where(p => p.EventId == eventId)
            .Include(p => p.User).ToListAsync();

        var planner = new RidePlanner(TimeSpan.FromMinutes(ev.TimeToleranceMinutes));
        var results = new Dictionary<Leg, PlanResult>();
        foreach (var leg in new[] { Leg.Odhod, Leg.Povratek })
        {
            var legOffers = offers.Where(o => o.Leg == leg).Select(ToPlan).ToList();
            var assigned = new List<PlanAssignment>();
            var unassigned = new List<UnassignedRequest>();
            foreach (var r in requests.Where(r => r.Leg == leg))
            {
                if (r.AssignedOfferId is { } oid)
                {
                    assigned.Add(new PlanAssignment(r.Id, oid, r.AssignmentLocked));
                    continue;
                }
                var pr = new PlanRequest(r.Id, r.FromLocationId, r.ToLocationId, r.PreferredTime);
                var anyCompatible = legOffers.Any(o => planner.IsCompatible(o, pr));
                unassigned.Add(new UnassignedRequest(r.Id,
                    anyCompatible ? UnassignedReason.PremaloMest : UnassignedReason.NiUstreznegaVozila));
            }
            results[leg] = new PlanResult(assigned, unassigned);
        }

        var warnings = CoverageAnalyzer.Analyze(
            participations.Select(p => new AttendeeInfo(p.UserId, DisplayName(p.User), p.OutboundMode, p.ReturnMode)).ToList(),
            offers.Select(o => new OfferInfo(o.Id, o.Leg, o.Label, o.DriverUserId, o.Departure)).ToList(),
            requests.Select(r => new RequestInfo(r.Id, r.Leg, r.UserId, $"{r.FromLocation.Name} → {r.ToLocation.Name}")).ToList(),
            results, ev.StartTime, ev.EndTime);

        return new EventOverview
        {
            Event = ev,
            Offers = offers,
            Requests = requests,
            Participations = participations.OrderBy(p => DisplayName(p.User)).ToList(),
            Warnings = warnings,
        };
    }

    public static string DisplayName(AppUser u) => string.IsNullOrWhiteSpace(u.FullName) ? u.Id : u.FullName;
}
