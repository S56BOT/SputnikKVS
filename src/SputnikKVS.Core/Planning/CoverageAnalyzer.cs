namespace SputnikKVS.Core.Planning;

public enum Severity
{
    /// <summary>Nekdo bo ostal brez prevoza.</summary>
    Kriticno = 0,
    /// <summary>Manjka podatek ali je nekaj sumljivo.</summary>
    Opozorilo = 1,
    /// <summary>Informacija (npr. menjava vozila med odhodom in povratkom).</summary>
    Info = 2,
}

public sealed record PlanWarning(Severity Severity, Leg? Leg, string Message, string? UserId = null);

public sealed record AttendeeInfo(string UserId, string Name, TravelMode Outbound, TravelMode Return)
{
    public TravelMode Mode(Leg leg) => leg == Leg.Odhod ? Outbound : Return;
}

public sealed record RequestInfo(int Id, Leg Leg, string UserId, string Route);

/// <param name="DriverUserId">Null za zunanjega ponudnika.</param>
public sealed record OfferInfo(int Id, Leg Leg, string Label, string? DriverUserId, DateTime Departure);

/// <summary>
/// Preveri, ali ima vsak udeleženec urejen prevoz v obe smeri, in vrne seznam opozoril.
/// Kritična opozorila pomenijo, da bi nekdo ostal doma ali na dogodku.
/// </summary>
public static class CoverageAnalyzer
{
    public static IReadOnlyList<PlanWarning> Analyze(
        IReadOnlyList<AttendeeInfo> attendees,
        IReadOnlyList<OfferInfo> offers,
        IReadOnlyList<RequestInfo> requests,
        IReadOnlyDictionary<Leg, PlanResult> results,
        DateTime eventStart,
        DateTime eventEnd)
    {
        var warnings = new List<PlanWarning>();
        var names = attendees.ToDictionary(a => a.UserId, a => a.Name);
        string NameOf(string userId) => names.TryGetValue(userId, out var n) ? n : userId;
        var offersById = offers.ToDictionary(o => o.Id);

        // 1) Nepokriti potniki.
        foreach (var leg in new[] { Leg.Odhod, Leg.Povratek })
        {
            if (!results.TryGetValue(leg, out var result)) continue;
            foreach (var u in result.Unassigned)
            {
                var req = requests.First(r => r.Id == u.RequestId);
                var reason = u.Reason == UnassignedReason.NiUstreznegaVozila
                    ? "nobeno vozilo ne pelje po tej relaciji (ali ne ob želeni uri)"
                    : "vsa ustrezna vozila so polna";
                var where = leg == Leg.Odhod ? "ostane doma" : "ostane na dogodku";
                warnings.Add(new PlanWarning(Severity.Kriticno, leg,
                    $"{NameOf(req.UserId)} {where} ({LegText.Name(leg)} {req.Route}): {reason}.", req.UserId));
            }
        }

        // 2) Neopredeljene smeri.
        foreach (var a in attendees)
        {
            foreach (var leg in new[] { Leg.Odhod, Leg.Povratek })
            {
                if (a.Mode(leg) != TravelMode.Neopredeljeno) continue;
                var other = a.Mode(leg == Leg.Odhod ? Leg.Povratek : Leg.Odhod);
                var severity = leg == Leg.Povratek && other is TravelMode.Vozim or TravelMode.Potrebujem
                    ? Severity.Kriticno // pripeljal se bo, nazaj pa nima urejeno
                    : Severity.Opozorilo;
                warnings.Add(new PlanWarning(severity, leg,
                    $"{a.Name} nima urejenega prevoza za {LegText.Name(leg)}.", a.UserId));
            }
        }

        // 3) Voznik pripelje avto, nazaj pa ga ne pelje.
        foreach (var a in attendees.Where(a => a.Outbound == TravelMode.Vozim && a.Return is TravelMode.Potrebujem))
        {
            warnings.Add(new PlanWarning(Severity.Info, Leg.Povratek,
                $"{a.Name} pripelje avto, za povratek pa išče prevoz (avto ostane na dogodku).", a.UserId));
        }

        // 4) Časovna skladnost vozil z dogodkom.
        foreach (var o in offers)
        {
            if (o.Leg == Leg.Odhod && o.Departure > eventStart)
                warnings.Add(new PlanWarning(Severity.Opozorilo, Leg.Odhod,
                    $"{o.Label}: odhod ({o.Departure:dd.MM. HH:mm}) je po začetku dogodka ({eventStart:dd.MM. HH:mm})."));
            if (o.Leg == Leg.Povratek && o.Departure < eventEnd)
                warnings.Add(new PlanWarning(Severity.Info, Leg.Povratek,
                    $"{o.Label}: povratek ({o.Departure:dd.MM. HH:mm}) je pred koncem dogodka ({eventEnd:dd.MM. HH:mm})."));
        }

        // 5) Menjave: potnik se vrača z drugim vozilom/voznikom kot je prišel.
        if (results.TryGetValue(Leg.Odhod, out var outRes) && results.TryGetValue(Leg.Povratek, out var retRes))
        {
            var outByUser = requests.Where(r => r.Leg == Leg.Odhod).ToDictionary(r => r.UserId, r => r.Id);
            foreach (var rr in requests.Where(r => r.Leg == Leg.Povratek))
            {
                if (!outByUser.TryGetValue(rr.UserId, out var outReqId)) continue;
                var outOffer = outRes.OfferFor(outReqId);
                var retOffer = retRes.OfferFor(rr.Id);
                if (outOffer is null || retOffer is null) continue;
                var a = offersById[outOffer.Value];
                var b = offersById[retOffer.Value];
                var same = a.DriverUserId is not null ? a.DriverUserId == b.DriverUserId : a.Label == b.Label;
                if (!same)
                    warnings.Add(new PlanWarning(Severity.Info, Leg.Povratek,
                        $"Menjava: {NameOf(rr.UserId)} pride z {a.Label}, vrne se z {b.Label}.", rr.UserId));
            }
        }

        return warnings
            .OrderBy(w => w.Severity)
            .ThenBy(w => w.Leg)
            .ToList();
    }
}
