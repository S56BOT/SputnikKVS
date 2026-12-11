using Microsoft.AspNetCore.Mvc.RazorPages;
using SputnikKVS.Web.Auth;

namespace SputnikKVS.Web.Pages;

/// <summary>Skupna stran »Ni dostopa« (PortalKVS/SKUPNO.md): uporabnik, potrebna in trenutna vloga, skupine, ki vlogo dodelijo.</summary>
public class NiDostopaModel(IConfiguration config) : PageModel
{
    public string Ime { get; private set; } = "";
    public string Trenutna { get; private set; } = "";
    public string Potrebna { get; private set; } = "";
    public List<string> Skupine { get; } = [];

    public void OnGet(string? ReturnUrl)
    {
        Ime = User.Identity?.Name ?? "neznan";
        Trenutna = VlogeIzAd.NazivVloge(User);
        // Stran za skrbnike (/Admin, ročna razporeditev) zahteva Skrbnik, ostalo Uporabnik.
        var i = ReturnUrl?.StartsWith("/Admin", StringComparison.OrdinalIgnoreCase) == true || User.IsInRole(Vloge.Uporabnik) ? 1 : 0;
        Potrebna = Vloge.Hierarhija[i].Naziv + (i < Vloge.Hierarhija.Length - 1 ? " ali višja" : "");
        for (var j = i; j < Vloge.Hierarhija.Length; j++)
            foreach (var s in config.GetSection($"Vloge:{Vloge.Hierarhija[j].Kljuc}").Get<string[]>() ?? [])
                if (!Skupine.Contains(s, StringComparer.OrdinalIgnoreCase)) Skupine.Add(s);
    }
}
