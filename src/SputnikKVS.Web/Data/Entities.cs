using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using SputnikKVS.Core;

namespace SputnikKVS.Web.Data;

public class AppUser : IdentityUser
{
    [MaxLength(100)]
    public string FullName { get; set; } = "";
}

/// <summary>Kraj pobiranja ali cilj.</summary>
public class Location
{
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; } = "";
}

/// <summary>Dogodek, ki ga razpiše administrator.</summary>
public class Event
{
    public int Id { get; set; }

    [Required, MaxLength(200)]
    public string Name { get; set; } = "";

    [MaxLength(4000)]
    public string? Description { get; set; }

    public int LocationId { get; set; }
    public Location Location { get; set; } = null!;

    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }

    /// <summary>Do kdaj se lahko uporabniki prijavljajo/spreminjajo. Null = do začetka.</summary>
    public DateTime? RegistrationDeadline { get; set; }

    /// <summary>Dovoljeno odstopanje med želeno uro potnika in uro odhoda vozila.</summary>
    public int TimeToleranceMinutes { get; set; } = 60;

    public List<Participation> Participations { get; set; } = [];
    public List<RideOffer> Offers { get; set; } = [];
    public List<RideRequest> Requests { get; set; } = [];
}

/// <summary>Udeležba uporabnika na dogodku in način prevoza za vsako smer.</summary>
public class Participation
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public Event Event { get; set; } = null!;

    [Required]
    public string UserId { get; set; } = "";
    public AppUser User { get; set; } = null!;

    public TravelMode OutboundMode { get; set; }
    public TravelMode ReturnMode { get; set; }

    public TravelMode Mode(Leg leg) => leg == Leg.Odhod ? OutboundMode : ReturnMode;
}

/// <summary>Vozilo za eno smer: zasebni voznik (DriverUserId) ali zunanji ponudnik (ExternalName).</summary>
public class RideOffer
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public Event Event { get; set; } = null!;
    public Leg Leg { get; set; }

    public string? DriverUserId { get; set; }
    public AppUser? Driver { get; set; }

    [MaxLength(200)]
    public string? ExternalName { get; set; }

    [MaxLength(100)]
    public string? ExternalContact { get; set; }

    [Range(1, 100)]
    public int Seats { get; set; }

    public DateTime Departure { get; set; }

    [MaxLength(1000)]
    public string? Notes { get; set; }

    public List<RideOfferStop> Stops { get; set; } = [];
    public List<RideRequest> Passengers { get; set; } = [];

    public bool IsExternal => DriverUserId is null;

    public string Label => IsExternal
        ? $"zunanji prevoz {ExternalName}"
        : $"avto {Driver?.FullName ?? "?"}";

    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public IEnumerable<RideOfferStop> OrderedStops => Stops.OrderBy(s => s.Order);
}

public class RideOfferStop
{
    public int Id { get; set; }
    public int RideOfferId { get; set; }
    public RideOffer RideOffer { get; set; } = null!;
    public int Order { get; set; }
    public int LocationId { get; set; }
    public Location Location { get; set; } = null!;
}

/// <summary>Potreba po prevozu za eno smer, z razporeditvijo v vozilo.</summary>
public class RideRequest
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public Event Event { get; set; } = null!;
    public Leg Leg { get; set; }

    [Required]
    public string UserId { get; set; } = "";
    public AppUser User { get; set; } = null!;

    public int FromLocationId { get; set; }
    public Location FromLocation { get; set; } = null!;
    public int ToLocationId { get; set; }
    public Location ToLocation { get; set; } = null!;

    /// <summary>Želena ura odhoda. Null = kadarkoli.</summary>
    public DateTime? PreferredTime { get; set; }

    [MaxLength(1000)]
    public string? Notes { get; set; }

    public int? AssignedOfferId { get; set; }
    public RideOffer? AssignedOffer { get; set; }

    /// <summary>Ročno določena razporeditev; algoritem je ne spreminja.</summary>
    public bool AssignmentLocked { get; set; }
}
