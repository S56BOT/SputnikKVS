using SputnikKVS.Core;
using SputnikKVS.Core.Planning;

namespace SputnikKVS.Tests;

public class RidePlannerTests
{
    // Kraji
    private const int Ljubljana = 1, Kranj = 2, Jesenice = 3, Bled = 4, Celje = 5;

    private static readonly DateTime T0 = new(2027, 1, 15, 17, 0, 0);
    private static readonly RidePlanner Planner = new(TimeSpan.FromMinutes(60));

    private static PlanOffer Car(int id, int seats, params int[] stops) => new(id, stops, seats, T0);
    private static PlanRequest Req(int id, int from, int to, DateTime? time = null, params int[] preferred) =>
        new(id, from, to, time, preferred.Length > 0 ? preferred.ToHashSet() : null);

    [Fact]
    public void Vsi_dobijo_prevoz_ko_je_dovolj_mest()
    {
        var offers = new[] { Car(1, 3, Ljubljana, Kranj, Bled), Car(2, 4, Celje, Ljubljana, Bled) };
        var requests = new[]
        {
            Req(10, Ljubljana, Bled), Req(11, Kranj, Bled), Req(12, Celje, Bled), Req(13, Ljubljana, Bled),
        };

        var result = Planner.Plan(offers, requests);

        Assert.Empty(result.Unassigned);
        Assert.Equal(4, result.Assignments.Count);
        Assert.Equal(2, result.OfferFor(12)); // iz Celja pelje samo vozilo 2
        Assert.Equal(1, result.OfferFor(11)); // iz Kranja pelje samo vozilo 1
    }

    [Fact]
    public void Brez_vozila_na_relaciji_je_razlog_NiUstreznegaVozila()
    {
        var result = Planner.Plan([Car(1, 3, Ljubljana, Bled)], [Req(10, Celje, Bled)]);

        var u = Assert.Single(result.Unassigned);
        Assert.Equal(UnassignedReason.NiUstreznegaVozila, u.Reason);
    }

    [Fact]
    public void Polno_vozilo_je_razlog_PremaloMest()
    {
        var result = Planner.Plan([Car(1, 1, Ljubljana, Bled)], [Req(10, Ljubljana, Bled), Req(11, Ljubljana, Bled)]);

        Assert.Single(result.Assignments);
        Assert.Equal(UnassignedReason.PremaloMest, Assert.Single(result.Unassigned).Reason);
    }

    [Fact]
    public void Smer_poti_mora_biti_pravilna()
    {
        // Vozilo pelje Ljubljana -> Bled; potnik bi šel Bled -> Ljubljana.
        var result = Planner.Plan([Car(1, 3, Ljubljana, Bled)], [Req(10, Bled, Ljubljana)]);
        Assert.Single(result.Unassigned);
    }

    [Fact]
    public void Ura_izven_tolerance_ni_zdruzljiva()
    {
        var result = Planner.Plan(
            [Car(1, 3, Ljubljana, Bled)],
            [Req(10, Ljubljana, Bled, T0.AddHours(3)), Req(11, Ljubljana, Bled, T0.AddMinutes(30))]);

        Assert.Equal(UnassignedReason.NiUstreznegaVozila, Assert.Single(result.Unassigned).Reason);
        Assert.Equal(1, result.OfferFor(11));
    }

    [Fact]
    public void Najbolj_omejen_potnik_ima_prednost()
    {
        // Vozilo 1 (1 mesto) pelje iz Kranja in Ljubljane, vozilo 2 (1 mesto) samo iz Ljubljane.
        // Kranjčan lahko gre samo z vozilom 1, zato mora Ljubljančan v vozilo 2.
        var offers = new[] { Car(1, 1, Ljubljana, Kranj, Bled), Car(2, 1, Ljubljana, Bled) };
        var requests = new[] { Req(10, Ljubljana, Bled), Req(11, Kranj, Bled) };

        var result = Planner.Plan(offers, requests);

        Assert.Empty(result.Unassigned);
        Assert.Equal(1, result.OfferFor(11));
        Assert.Equal(2, result.OfferFor(10));
    }

    [Fact]
    public void Povecevalna_pot_premakne_obstojecega_potnika()
    {
        // Obstoječa razporeditev: Ljubljančan sedi v vozilu 1. Pride Kranjčan, ki lahko samo v vozilo 1.
        var offers = new[] { Car(1, 1, Ljubljana, Kranj, Bled), Car(2, 1, Ljubljana, Bled) };
        var requests = new[] { Req(10, Ljubljana, Bled), Req(11, Kranj, Bled) };
        var existing = new[] { new ExistingAssignment(10, 1, Locked: false) };

        var result = Planner.Plan(offers, requests, existing);

        Assert.Empty(result.Unassigned);
        Assert.Equal(1, result.OfferFor(11));
        Assert.Equal(2, result.OfferFor(10));
    }

    [Fact]
    public void Zaklenjena_razporeditev_se_ne_premakne()
    {
        var offers = new[] { Car(1, 1, Ljubljana, Kranj, Bled), Car(2, 1, Ljubljana, Bled) };
        var requests = new[] { Req(10, Ljubljana, Bled), Req(11, Kranj, Bled) };
        var existing = new[] { new ExistingAssignment(10, 1, Locked: true) };

        var result = Planner.Plan(offers, requests, existing);

        Assert.Equal(1, result.OfferFor(10));
        Assert.True(result.Assignments.Single(a => a.RequestId == 10).Locked);
        Assert.Equal(11, Assert.Single(result.Unassigned).RequestId);
    }

    [Fact]
    public void Zaklenjena_razporeditev_velja_tudi_izven_casovne_tolerance()
    {
        var offers = new[] { Car(1, 1, Ljubljana, Bled) };
        var requests = new[] { Req(10, Ljubljana, Bled, T0.AddHours(5)) };

        Assert.Single(Planner.Plan(offers, requests).Unassigned);
        var locked = Planner.Plan(offers, requests, [new ExistingAssignment(10, 1, Locked: true)]);
        Assert.Equal(1, locked.OfferFor(10));
    }

    [Fact]
    public void Obstojece_veljavne_razporeditve_ostanejo()
    {
        var offers = new[] { Car(1, 3, Ljubljana, Bled), Car(2, 3, Ljubljana, Bled) };
        var requests = new[] { Req(10, Ljubljana, Bled), Req(11, Ljubljana, Bled) };
        var existing = new[] { new ExistingAssignment(10, 2, false), new ExistingAssignment(11, 1, false) };

        var result = Planner.Plan(offers, requests, existing);

        Assert.Equal(2, result.OfferFor(10));
        Assert.Equal(1, result.OfferFor(11));
    }

    [Fact]
    public void Kapaciteta_po_odsekih_omogoca_menjavo_na_poti()
    {
        // 1 mesto: potnik A Ljubljana->Kranj, potnik B Kranj->Bled. Sedež je prost na vsakem odseku.
        var result = Planner.Plan(
            [Car(1, 1, Ljubljana, Kranj, Bled)],
            [Req(10, Ljubljana, Kranj), Req(11, Kranj, Bled)]);

        Assert.Empty(result.Unassigned);
    }

    [Fact]
    public void Prekrivajoca_odseka_ne_presezeta_kapacitete()
    {
        var result = Planner.Plan(
            [Car(1, 1, Ljubljana, Kranj, Jesenice, Bled)],
            [Req(10, Ljubljana, Jesenice), Req(11, Kranj, Bled)]);

        Assert.Single(result.Unassigned);
    }

    [Fact]
    public void Prednostno_vozilo_ima_prednost()
    {
        var offers = new[] { Car(1, 3, Bled, Ljubljana), Car(2, 3, Bled, Ljubljana) };
        var requests = new[] { Req(10, Bled, Ljubljana, null, 2) };

        var result = Planner.Plan(offers, requests);

        Assert.Equal(2, result.OfferFor(10));
    }

    [Fact]
    public void Zunanji_ponudnik_z_vec_mesti()
    {
        var bus = new PlanOffer(99, [Ljubljana, Bled], 50, T0);
        var requests = Enumerable.Range(1, 50).Select(i => Req(i, Ljubljana, Bled)).ToArray();

        var result = Planner.Plan([bus, Car(1, 2, Ljubljana, Bled)], requests);

        Assert.Empty(result.Unassigned);
        Assert.Equal(50, result.Assignments.Count);
    }

    [Fact]
    public void Nihce_ni_razporejen_dvakrat_in_kapaciteta_ni_presezena()
    {
        var rnd = new Random(42);
        int[] places = [Ljubljana, Kranj, Jesenice, Celje];
        var offers = Enumerable.Range(1, 15).Select(i =>
        {
            var start = places[rnd.Next(places.Length)];
            var via = places[rnd.Next(places.Length)];
            int[] stops = via == start ? [start, Bled] : [start, via, Bled];
            return Car(i, rnd.Next(1, 5), stops);
        }).ToArray();
        var requests = Enumerable.Range(100, 60)
            .Select(i => Req(i, places[rnd.Next(places.Length)], Bled))
            .ToArray();

        var result = Planner.Plan(offers, requests);

        Assert.Equal(requests.Length, result.Assignments.Count + result.Unassigned.Count);
        Assert.Equal(result.Assignments.Count, result.Assignments.Select(a => a.RequestId).Distinct().Count());
        foreach (var o in offers)
        {
            for (var seg = 0; seg < o.Stops.Count - 1; seg++)
            {
                var load = result.Assignments.Where(a => a.OfferId == o.Id).Count(a =>
                {
                    var r = requests.Single(x => x.Id == a.RequestId);
                    var span = RidePlanner.RouteSpan(o, r.FromLocationId, r.ToLocationId)!.Value;
                    return span.From <= seg && seg < span.To;
                });
                Assert.True(load <= o.Seats, $"Vozilo {o.Id} odsek {seg}: {load} > {o.Seats}");
            }
        }

        // Optimalnost za primer z enim ciljem: vsak kraj posebej ne sme imeti nerazporejenih,
        // če je skupna kapaciteta vozil, ki gredo skozi ta kraj, še nezapolnjena.
        foreach (var u in result.Unassigned)
        {
            var r = requests.Single(x => x.Id == u.RequestId);
            foreach (var o in offers.Where(o => Planner.IsCompatible(o, r)))
            {
                var span = RidePlanner.RouteSpan(o, r.FromLocationId, r.ToLocationId)!.Value;
                var full = Enumerable.Range(span.From, span.To - span.From).Any(seg =>
                    result.Assignments.Where(a => a.OfferId == o.Id).Count(a =>
                    {
                        var x = requests.Single(q => q.Id == a.RequestId);
                        var s = RidePlanner.RouteSpan(o, x.FromLocationId, x.ToLocationId)!.Value;
                        return s.From <= seg && seg < s.To;
                    }) >= o.Seats);
                Assert.True(full, $"Potnik {r.Id} nerazporejen, vozilo {o.Id} pa ima prostor.");
            }
        }
    }
}

public class CoverageAnalyzerTests
{
    private static readonly DateTime Start = new(2027, 1, 15, 18, 0, 0);
    private static readonly DateTime End = new(2027, 1, 15, 23, 0, 0);

    [Fact]
    public void Nerazporejen_potnik_v_povratku_je_kriticen()
    {
        var attendees = new[] { new AttendeeInfo("u1", "Ana", TravelMode.Potrebujem, TravelMode.Potrebujem) };
        var requests = new[] { new RequestInfo(1, Leg.Odhod, "u1", "LJ → Bled"), new RequestInfo(2, Leg.Povratek, "u1", "Bled → LJ") };
        var results = new Dictionary<Leg, PlanResult>
        {
            [Leg.Odhod] = new([new PlanAssignment(1, 7, false)], []),
            [Leg.Povratek] = new([], [new UnassignedRequest(2, UnassignedReason.PremaloMest)]),
        };
        var offers = new[] { new OfferInfo(7, Leg.Odhod, "Avto Boštjan", "u9", Start.AddHours(-1)) };

        var w = CoverageAnalyzer.Analyze(attendees, offers, requests, results, Start, End);

        var crit = Assert.Single(w, x => x.Severity == Severity.Kriticno);
        Assert.Contains("ostane na dogodku", crit.Message);
    }

    [Fact]
    public void Neopredeljen_povratek_po_odhodu_je_kriticen()
    {
        var attendees = new[] { new AttendeeInfo("u1", "Ana", TravelMode.Vozim, TravelMode.Neopredeljeno) };

        var w = CoverageAnalyzer.Analyze(attendees, [], [], new Dictionary<Leg, PlanResult>(), Start, End);

        Assert.Contains(w, x => x.Severity == Severity.Kriticno && x.Leg == Leg.Povratek);
    }

    [Fact]
    public void Menjava_voznika_je_informacija()
    {
        var attendees = new[] { new AttendeeInfo("u1", "Ana", TravelMode.Potrebujem, TravelMode.Potrebujem) };
        var requests = new[] { new RequestInfo(1, Leg.Odhod, "u1", "a"), new RequestInfo(2, Leg.Povratek, "u1", "b") };
        var offers = new[]
        {
            new OfferInfo(7, Leg.Odhod, "Avto Boštjan", "u9", Start.AddHours(-1)),
            new OfferInfo(8, Leg.Povratek, "Avto Mojca", "u8", End.AddMinutes(30)),
        };
        var results = new Dictionary<Leg, PlanResult>
        {
            [Leg.Odhod] = new([new PlanAssignment(1, 7, false)], []),
            [Leg.Povratek] = new([new PlanAssignment(2, 8, false)], []),
        };

        var w = CoverageAnalyzer.Analyze(attendees, offers, requests, results, Start, End);

        Assert.Single(w);
        Assert.Equal(Severity.Info, w[0].Severity);
        Assert.StartsWith("Menjava", w[0].Message);
    }
}
