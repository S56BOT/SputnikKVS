using SputnikKVS.Web.Data;

namespace SputnikKVS.Web.Services;

/// <summary>Dnevnik prijav in sprememb (stara in nova vrednost). Zapis se shrani s klicateljevim SaveChanges.</summary>
public sealed class Dnevnik(AppDbContext db)
{
    public void Zapisi(string uporabnik, string akcija, string entiteta, string? id, string? staro, string? novo, int? dogodek = null) =>
        db.AuditLogs.Add(new AuditLog
        {
            Timestamp = DateTime.Now,
            UserName = uporabnik,
            Action = akcija,
            Entity = entiteta,
            EntityId = id,
            EventId = dogodek,
            OldValue = staro,
            NewValue = novo,
        });
}
