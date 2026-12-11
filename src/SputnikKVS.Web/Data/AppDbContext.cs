using Microsoft.EntityFrameworkCore;

namespace SputnikKVS.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<Participation> Participations => Set<Participation>();
    public DbSet<RideOffer> RideOffers => Set<RideOffer>();
    public DbSet<RideOfferStop> RideOfferStops => Set<RideOfferStop>();
    public DbSet<RideRequest> RideRequests => Set<RideRequest>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<AppUser>().ToTable("Users");
        b.Entity<AuditLog>().HasIndex(a => a.Timestamp);
        b.Entity<AuditLog>().HasIndex(a => a.EventId);

        b.Entity<Location>().HasIndex(l => l.Name).IsUnique();

        b.Entity<Event>()
            .HasOne(e => e.Location).WithMany().OnDelete(DeleteBehavior.Restrict);

        b.Entity<Participation>()
            .HasIndex(p => new { p.EventId, p.UserId }).IsUnique();
        b.Entity<Participation>()
            .HasOne(p => p.Event).WithMany(e => e.Participations).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Participation>()
            .HasOne(p => p.User).WithMany().OnDelete(DeleteBehavior.NoAction);

        b.Entity<RideOffer>()
            .HasOne(o => o.Event).WithMany(e => e.Offers).OnDelete(DeleteBehavior.Cascade);
        b.Entity<RideOffer>()
            .HasOne(o => o.Driver).WithMany().HasForeignKey(o => o.DriverUserId).OnDelete(DeleteBehavior.NoAction);

        b.Entity<RideOfferStop>()
            .HasOne(s => s.RideOffer).WithMany(o => o.Stops).OnDelete(DeleteBehavior.Cascade);
        b.Entity<RideOfferStop>()
            .HasOne(s => s.Location).WithMany().OnDelete(DeleteBehavior.Restrict);

        b.Entity<RideRequest>()
            .HasIndex(r => new { r.EventId, r.Leg, r.UserId }).IsUnique();
        b.Entity<RideRequest>()
            .HasOne(r => r.Event).WithMany(e => e.Requests).OnDelete(DeleteBehavior.Cascade);
        b.Entity<RideRequest>()
            .HasOne(r => r.User).WithMany().OnDelete(DeleteBehavior.NoAction);
        b.Entity<RideRequest>()
            .HasOne(r => r.FromLocation).WithMany().OnDelete(DeleteBehavior.Restrict);
        b.Entity<RideRequest>()
            .HasOne(r => r.ToLocation).WithMany().OnDelete(DeleteBehavior.Restrict);
        // Brisanje vozila na SQL Serverju: zaradi več kaskadnih poti (Event) ročno počistimo v kodi.
        b.Entity<RideRequest>()
            .HasOne(r => r.AssignedOffer).WithMany(o => o.Passengers)
            .HasForeignKey(r => r.AssignedOfferId).OnDelete(DeleteBehavior.ClientSetNull);
    }
}
