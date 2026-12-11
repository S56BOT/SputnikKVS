namespace SputnikKVS.Core.Planning;

/// <summary>Vozilo za eno smer: zasebni voznik ali zunanji ponudnik.</summary>
/// <param name="Stops">Urejen seznam krajev na poti (prvi = začetek, zadnji = cilj).</param>
/// <param name="Seats">Prosta mesta za potnike (brez voznika).</param>
public sealed record PlanOffer(
    int Id,
    IReadOnlyList<int> Stops,
    int Seats,
    DateTime Departure);

/// <summary>Potreba po prevozu za eno smer.</summary>
/// <param name="PreferredOfferIds">Vozila, ki imajo prednost (npr. isti voznik kot v drugi smeri).</param>
public sealed record PlanRequest(
    int Id,
    int FromLocationId,
    int ToLocationId,
    DateTime? PreferredTime,
    IReadOnlySet<int>? PreferredOfferIds = null);

/// <summary>Obstoječa razporeditev. Zaklenjene (ročne) se ne premikajo.</summary>
public sealed record ExistingAssignment(int RequestId, int OfferId, bool Locked);

public enum UnassignedReason
{
    /// <summary>Nobeno vozilo ne pelje po tej relaciji v dovoljenem času.</summary>
    NiUstreznegaVozila,
    /// <summary>Ustrezna vozila obstajajo, a so polna.</summary>
    PremaloMest,
}

public sealed record PlanAssignment(int RequestId, int OfferId, bool Locked);

public sealed record UnassignedRequest(int RequestId, UnassignedReason Reason);

public sealed record PlanResult(
    IReadOnlyList<PlanAssignment> Assignments,
    IReadOnlyList<UnassignedRequest> Unassigned)
{
    public int? OfferFor(int requestId) =>
        Assignments.FirstOrDefault(a => a.RequestId == requestId)?.OfferId;
}

/// <summary>
/// Razporedi potnike v vozila za eno smer.
///
/// Pravila:
/// <list type="bullet">
/// <item>Potnik je združljiv z vozilom, če je njegov kraj vstopa na poti vozila pred krajem izstopa
/// in je (če je podana) želena ura znotraj tolerance od ure odhoda vozila.</item>
/// <item>Kapaciteta se preverja po odsekih poti, zato lahko isti sedež uporabita dva potnika na različnih odsekih.</item>
/// <item>Zaklenjene razporeditve ostanejo. Veljavne nezaklenjene razporeditve se ohranijo (stabilnost),
/// lahko pa se premaknejo, če s tem dobi prevoz nekdo, ki ga sicer ne bi.</item>
/// <item>Najprej se razporedijo najbolj omejeni potniki (najmanj združljivih vozil).
/// Če ni prostega mesta, algoritem išče verigo premikov (povečevalno pot) do globine <see cref="MaxAugmentDepth"/>.</item>
/// </list>
/// </summary>
public sealed class RidePlanner
{
    public const int MaxAugmentDepth = 4;

    private readonly TimeSpan _tolerance;

    public RidePlanner(TimeSpan timeTolerance)
    {
        _tolerance = timeTolerance;
    }

    /// <summary>Indeksa odseka poti [from, to) ali null, če vozilo ne pelje po relaciji.</summary>
    public static (int From, int To)? RouteSpan(PlanOffer offer, int fromLocationId, int toLocationId)
    {
        for (var i = 0; i < offer.Stops.Count - 1; i++)
        {
            if (offer.Stops[i] != fromLocationId) continue;
            for (var j = offer.Stops.Count - 1; j > i; j--)
            {
                if (offer.Stops[j] == toLocationId) return (i, j);
            }
        }
        return null;
    }

    public bool IsCompatible(PlanOffer offer, PlanRequest request)
    {
        if (offer.Seats <= 0) return false;
        if (RouteSpan(offer, request.FromLocationId, request.ToLocationId) is null) return false;
        if (request.PreferredTime is { } t && (offer.Departure - t).Duration() > _tolerance) return false;
        return true;
    }

    public PlanResult Plan(
        IReadOnlyList<PlanOffer> offers,
        IReadOnlyList<PlanRequest> requests,
        IReadOnlyList<ExistingAssignment>? existing = null)
    {
        var state = new State(offers, requests, this);
        existing ??= [];

        // 1) Zaklenjene, nato 2) obstoječe veljavne razporeditve.
        foreach (var e in existing.OrderByDescending(e => e.Locked))
        {
            if (!state.Requests.TryGetValue(e.RequestId, out var r)) continue;
            if (state.AssignedOffer.ContainsKey(r.Id)) continue;
            if (!state.Offers.TryGetValue(e.OfferId, out var o)) continue;
            // Zaklenjena (ročna) razporeditev mora ustrezati samo poti; nezaklenjena tudi uri.
            if (e.Locked ? !state.OnRoute(o, r) : !state.Compatible[r.Id].Contains(o.Id)) continue;
            if (!state.Fits(o, r)) continue;
            state.Place(o, r, e.Locked);
        }

        // 3) Ostali: najbolj omejeni najprej.
        var pending = requests
            .Where(r => !state.AssignedOffer.ContainsKey(r.Id))
            .OrderBy(r => state.Compatible[r.Id].Count)
            .ThenBy(r => r.PreferredTime ?? DateTime.MaxValue)
            .ThenBy(r => r.Id)
            .ToList();

        var unassigned = new List<UnassignedRequest>();
        foreach (var r in pending)
        {
            if (state.Compatible[r.Id].Count == 0)
            {
                unassigned.Add(new UnassignedRequest(r.Id, UnassignedReason.NiUstreznegaVozila));
                continue;
            }

            if (state.TryPlaceDirect(r)) continue;
            if (state.TryAugment(r, MaxAugmentDepth, new HashSet<int>())) continue;

            unassigned.Add(new UnassignedRequest(r.Id, UnassignedReason.PremaloMest));
        }

        var assignments = state.AssignedOffer
            .Select(kv => new PlanAssignment(kv.Key, kv.Value, state.Locked.Contains(kv.Key)))
            .OrderBy(a => a.RequestId)
            .ToList();

        return new PlanResult(assignments, unassigned.OrderBy(u => u.RequestId).ToList());
    }

    private sealed class State
    {
        public readonly Dictionary<int, PlanOffer> Offers;
        public readonly Dictionary<int, PlanRequest> Requests;
        public readonly Dictionary<int, List<int>> Compatible = new();
        public readonly Dictionary<int, int[]> Occupancy = new();
        public readonly Dictionary<int, int> AssignedOffer = new();
        public readonly Dictionary<int, List<int>> Passengers = new();
        public readonly HashSet<int> Locked = new();

        private readonly Dictionary<(int Offer, int Request), (int From, int To)> _spans = new();

        public State(IReadOnlyList<PlanOffer> offers, IReadOnlyList<PlanRequest> requests, RidePlanner planner)
        {
            Offers = offers.ToDictionary(o => o.Id);
            Requests = requests.ToDictionary(r => r.Id);
            foreach (var o in offers)
            {
                Occupancy[o.Id] = new int[Math.Max(0, o.Stops.Count - 1)];
                Passengers[o.Id] = new List<int>();
            }
            foreach (var r in requests)
            {
                var list = new List<int>();
                foreach (var o in offers)
                {
                    if (RouteSpan(o, r.FromLocationId, r.ToLocationId) is not { } span) continue;
                    _spans[(o.Id, r.Id)] = span; // tudi brez časovnega ujemanja: ročna razporeditev
                    if (planner.IsCompatible(o, r)) list.Add(o.Id);
                }
                Compatible[r.Id] = list;
            }
        }

        public bool OnRoute(PlanOffer o, PlanRequest r) => o.Seats > 0 && _spans.ContainsKey((o.Id, r.Id));

        public bool Fits(PlanOffer o, PlanRequest r)
        {
            var (from, to) = _spans[(o.Id, r.Id)];
            var occ = Occupancy[o.Id];
            for (var k = from; k < to; k++)
            {
                if (occ[k] >= o.Seats) return false;
            }
            return true;
        }

        /// <summary>Najmanj prostih mest na odsekih, ki jih potnik potrebuje.</summary>
        private int FreeOnSpan(PlanOffer o, PlanRequest r)
        {
            var (from, to) = _spans[(o.Id, r.Id)];
            var occ = Occupancy[o.Id];
            var free = int.MaxValue;
            for (var k = from; k < to; k++) free = Math.Min(free, o.Seats - occ[k]);
            return free;
        }

        public void Place(PlanOffer o, PlanRequest r, bool locked = false)
        {
            var (from, to) = _spans[(o.Id, r.Id)];
            var occ = Occupancy[o.Id];
            for (var k = from; k < to; k++) occ[k]++;
            AssignedOffer[r.Id] = o.Id;
            Passengers[o.Id].Add(r.Id);
            if (locked) Locked.Add(r.Id);
        }

        public void Remove(PlanOffer o, PlanRequest r)
        {
            var (from, to) = _spans[(o.Id, r.Id)];
            var occ = Occupancy[o.Id];
            for (var k = from; k < to; k++) occ[k]--;
            AssignedOffer.Remove(r.Id);
            Passengers[o.Id].Remove(r.Id);
        }

        /// <summary>
        /// Izbira vozila: prednostno vozilo (isti voznik v obeh smereh), nato vozilo z najmanj
        /// prostimi mesti, ki še ustreza (zapolnjevanje vozil, manj avtomobilov), nato bližina ure.
        /// </summary>
        private IEnumerable<PlanOffer> Ranked(PlanRequest r) =>
            Compatible[r.Id]
                .Select(id => Offers[id])
                .OrderBy(o => r.PreferredOfferIds?.Contains(o.Id) == true ? 0 : 1)
                .ThenBy(o => Passengers[o.Id].Count == 0 ? 1 : 0)
                .ThenBy(o => FreeOnSpan(o, r))
                .ThenBy(o => r.PreferredTime is { } t ? (o.Departure - t).Duration() : TimeSpan.Zero)
                .ThenBy(o => o.Id);

        public bool TryPlaceDirect(PlanRequest r)
        {
            foreach (var o in Ranked(r))
            {
                if (!Fits(o, r)) continue;
                Place(o, r);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Povečevalna pot: v polnem vozilu poskusi premakniti nezaklenjenega potnika drugam,
        /// da se sprosti mesto. Če ne uspe, vse vrne v prejšnje stanje.
        /// </summary>
        public bool TryAugment(PlanRequest r, int depth, HashSet<int> visitedOffers)
        {
            foreach (var o in Ranked(r))
            {
                if (Fits(o, r))
                {
                    Place(o, r);
                    return true;
                }
                if (depth <= 0 || !visitedOffers.Add(o.Id)) continue;

                var (rf, rt) = _spans[(o.Id, r.Id)];
                foreach (var pid in Passengers[o.Id].ToList())
                {
                    if (Locked.Contains(pid)) continue;
                    var p = Requests[pid];
                    var (pf, pt) = _spans[(o.Id, pid)];
                    if (pt <= rf || pf >= rt) continue; // se ne prekrivata

                    Remove(o, p);
                    if (Fits(o, r))
                    {
                        Place(o, r);
                        var visited = new HashSet<int>(visitedOffers);
                        if (TryAugmentExcluding(p, o.Id, depth - 1, visited)) return true;
                        Remove(o, r);
                    }
                    Place(o, p);
                }
            }
            return false;
        }

        private bool TryAugmentExcluding(PlanRequest p, int excludedOffer, int depth, HashSet<int> visited)
        {
            visited.Add(excludedOffer);
            return TryAugment(p, depth, visited);
        }
    }
}
