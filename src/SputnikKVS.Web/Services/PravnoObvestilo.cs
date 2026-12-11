namespace SputnikKVS.Web.Services;

/// <summary>
/// Pravno obvestilo o lastništvu, zaupnosti in beleženju: ob prvi prijavi (potrditev), v nogi aplikacije in na vseh izpisih.
/// Besedila se lahko spremenijo v appsettings: »PravnoObvestilo:Lastnik/Kratko/Polno/Splet/Soglasje«.
/// Ob spremembi besedila morajo uporabniki obvestilo potrditi znova.
/// </summary>
public static class PravnoObvestilo
{
    public static string Lastnik { get; private set; } = "Kraški vodovod Sežana d.o.o.";
    /// <summary>Ena vrstica v nogi izpisov in e-pošte.</summary>
    public static string Kratko { get; private set; } = "";
    /// <summary>Celotno besedilo na koncu izpisov.</summary>
    public static string Polno { get; private set; } = "";
    /// <summary>Obvestilo v aplikaciji (noga, okno ob prvi prijavi).</summary>
    public static string Splet { get; private set; } = "";
    /// <summary>Izjava, ki jo uporabnik potrdi.</summary>
    public static string Soglasje { get; private set; } = "";
    /// <summary>Oznaka različice besedila (ob spremembi se obvestilo pokaže znova).</summary>
    public static string Razlicica { get; private set; } = "";

    public static void Nastavi(IConfiguration c)
    {
        Lastnik = c["PravnoObvestilo:Lastnik"] is { Length: > 0 } l ? l : Lastnik;
        Kratko = c["PravnoObvestilo:Kratko"] is { Length: > 0 } k ? k :
            $"ZAUPNO · Last družbe {Lastnik} · Razmnoževanje in posredovanje tretjim osebam brez pisnega soglasja ni dovoljeno.";
        Polno = c["PravnoObvestilo:Polno"] is { Length: > 0 } p ? p :
            $"PRAVNO OBVESTILO: Ta izpis in podatki v njem so last družbe {Lastnik} (KVS). Namenjeni so izključno notranji uporabi " +
            "pooblaščenih oseb KVS pri opravljanju delovnih nalog. Vsebujejo zaupne podatke " +
            "in osebne podatke zaposlenih (imena, telefonske številke, kraji in časi prevozov), ki jih KVS varuje kot poslovno skrivnost po Zakonu o poslovni skrivnosti (ZPosS) " +
            "in v skladu s predpisi o varstvu osebnih podatkov. Razmnoževanje, kopiranje, posredovanje tretjim osebam, objava ali drugačna " +
            "uporaba izpisa ali njegovega dela brez predhodnega pisnega soglasja KVS ni dovoljena. Nepooblaščena uporaba pomeni kršitev " +
            "delovnih ali pogodbenih obveznosti in lahko tudi zakona ter ima lahko za posledico disciplinsko, odškodninsko ali kazensko " +
            "odgovornost. Če ste izpis prejeli pomotoma, o tem nemudoma obvestite KVS, izpis pa uničite in ga ne uporabljajte.";
        Splet = c["PravnoObvestilo:Splet"] is { Length: > 0 } sp ? sp :
            $"PRAVNO OBVESTILO: Aplikacija Sputnik KVS ter podatki v njej so last družbe {Lastnik} (KVS) in so zaupni. " +
            "Dostop je dovoljen samo pooblaščenim osebam KVS in samo za opravljanje delovnih nalog. " +
            "Podatki o udeležencih dogodkov in prevozih (imena, telefonske številke, kraji in časi) so osebni podatki zaposlenih " +
            "in se smejo uporabiti samo za organizacijo prevoza na dogodek. " +
            "Razmnoževanje, izvoz za zasebne namene, posredovanje tretjim osebam ali objava podatkov brez predhodnega pisnega soglasja KVS ni dovoljena. " +
            "Nepooblaščena uporaba ima lahko za posledico disciplinsko, odškodninsko ali kazensko odgovornost. " +
            "Zaradi varnosti podatkov, sledljivosti in preverjanja zakonitosti uporabe KVS beleži vse prijave in odjave, vnose, " +
            "spremembe in brisanja podatkov (s staro in novo vrednostjo), izvoze, izpise in poslana poročila ter druge posege v aplikacijo, " +
            "skupaj z uporabniškim imenom ter datumom in časom. " +
            "Pravna podlaga za beleženje je zakonski in zakoniti interes KVS (točki (c) in (f) prvega odstavka 6. člena Splošne uredbe o varstvu podatkov – GDPR) " +
            "v povezavi z ZVOP-2 in ZPosS. " +
            "Zapisi se vodijo kot dnevnik obdelave po 22. členu ZVOP-2 in se hranijo dve leti od konca koledarskega leta, v katerem so nastali, " +
            "oziroma dlje, če tako določa drug zakon ali če so potrebni v postopku, ki še ni pravnomočno končan (21. člen ZVOP-2). " +
            "Uporabijo se lahko le za izkazovanje zakonitosti obdelave, notranji nadzor, zagotavljanje varnosti in ugotavljanje nepooblaščene uporabe, " +
            "na zahtevo pa se posredujejo pristojnemu organu. " +
            "Informacije o obdelavi osebnih podatkov in uveljavljanju pravic posameznikov daje pooblaščena oseba za varstvo podatkov KVS.";
        Soglasje = c["PravnoObvestilo:Soglasje"] is { Length: > 0 } so ? so :
            "IZJAVA UPORABNIKA: S klikom na »Prebral(a) sem in se strinjam« izjavljam, da sem pravno obvestilo prebral(a) in razumel(a), " +
            "da se z njim strinjam ter da se zavedam posledic njegove kršitve. Seznanjen(a) sem, da se moji vnosi, vpogledi, izvozi, izpisi, " +
            "spremembe in drugi posegi v aplikacijo beležijo z mojim uporabniškim imenom, datumom in časom ter hranijo v skladu z ZVOP-2 " +
            "(21. in 22. člen) in GDPR. Tudi ta izjava se zabeleži.";
        Razlicica = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(Splet + "|" + Polno + "|" + Soglasje)))[..12];
    }
}
