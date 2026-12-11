using System.Reflection;

namespace SputnikKVS.Web.Services;

public static class OAplikaciji
{
    public const string Ime = "Sputnik KVS";
    public const string Avtor = "Borut Hočevar - S56BOT";

    public static string Verzija { get; } =
        (typeof(OAplikaciji).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0")
        .Split('+')[0];

    /// <summary>Čas objave = čas zapisa sestava na disk.</summary>
    public static DateTime Build { get; } = File.GetLastWriteTime(typeof(OAplikaciji).Assembly.Location);
}
