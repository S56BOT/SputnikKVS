using Microsoft.AspNetCore.Mvc.Rendering;
using SputnikKVS.Web.Services;

namespace SputnikKVS.Web.Pages.Events;

public record LegFormView(string Prefix, LegForm Form, SelectList Locations, bool External = false);

public record MoveFormView(int EventId, SputnikKVS.Web.Data.RideRequest Request, List<SputnikKVS.Web.Data.RideOffer> Offers);
