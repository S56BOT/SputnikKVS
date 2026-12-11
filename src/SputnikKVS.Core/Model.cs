namespace SputnikKVS.Core;

/// <summary>Smer vožnje glede na dogodek.</summary>
public enum Leg
{
    Odhod = 0,
    Povratek = 1,
}

/// <summary>Kako udeleženec rešuje prevoz za posamezno smer.</summary>
public enum TravelMode
{
    /// <summary>Uporabnik za to smer še ni povedal ničesar. Sproži opozorilo.</summary>
    Neopredeljeno = 0,
    /// <summary>Uporabnik vozi in ponuja prosta mesta.</summary>
    Vozim = 1,
    /// <summary>Uporabnik potrebuje prevoz.</summary>
    Potrebujem = 2,
    /// <summary>Uporabnik prevoz za to smer uredi sam (ne potrebuje sistema).</summary>
    Sam = 3,
}

public static class LegText
{
    public static string Name(Leg leg) => leg == Leg.Odhod ? "odhod" : "povratek";
    public static string Title(Leg leg) => leg == Leg.Odhod ? "Odhod" : "Povratek";
}
