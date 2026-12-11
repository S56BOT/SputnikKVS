using Microsoft.AspNetCore.Mvc.RazorPages;
using SputnikKVS.Web.Auth;

namespace SputnikKVS.Web.Pages;

public class SkupineModel(IConfiguration config) : PageModel
{
    public List<string> Skupine { get; private set; } = [];
    public string Vloga { get; private set; } = "";
    public List<(string Naziv, string[] Vnosi)> Nastavitve { get; } = [];

    public void OnGet()
    {
        Skupine = VlogeIzAd.Skupine(User);
        Vloga = VlogeIzAd.NazivVloge(User);
        foreach (var v in Vloge.Hierarhija)
            Nastavitve.Add((v.Naziv, config.GetSection($"Vloge:{v.Kljuc}").Get<string[]>() ?? []));
    }
}
