# Sputnik KVS – organizacija prevozov na dogodke

Spletni portal, na katerem administrator razpiše dogodek, prijavljeni uporabniki pa za **odhod** in **povratek** ločeno povedo, ali vozijo (in koliko mest ponujajo), potrebujejo prevoz ali ga uredijo sami. Program sam razporedi potnike v vozila in opozori na vsakogar, ki bi ostal doma ali na dogodku.

## Funkcionalnosti

- **Dogodki** (administrator): ime, opis, kraj, začetek/konec, rok za prijavo, toleranca ure odhoda.
- **Prijava uporabnika** za vsako smer posebej:
  - *Vozim*: začetni kraj, do 3 vmesni postanki, cilj, ura odhoda, število prostih mest.
  - *Potrebujem prevoz*: kraj vstopa, kraj izstopa, (neobvezno) želena ura.
  - *Uredim sam* ali *Še ne vem*.
- **Zunanji ponudnik** (avtobus, kombi): administrator doda vozilo s poljubnim številom mest, potjo in uro.
- **Menjave med odhodom in povratkom**: smeri sta neodvisni; potnik se lahko pripelje z enim voznikom in vrne z drugim. Pregled menjave izpiše.
- **Samodejna razporeditev** ob vsaki spremembi (prijava, odjava, sprememba poti/mest, novo vozilo).
- **Ročni popravki** (administrator): premik potnika v drugo vozilo (zaklene razporeditev), odklep, odstranitev vozila, ponovni izračun.
- **Opozorila**:
  - *kritično*: potnik nima vozila (»ostane doma« / »ostane na dogodku«), udeleženec je prijavljen za odhod, povratka pa nima urejenega;
  - *opozorilo*: neopredeljena smer, vozilo za odhod odpelje po začetku dogodka;
  - *info*: menjava vozila, voznik pripelje avto in se vrača s kom drugim, povratek pred koncem dogodka.
- **Moj prevoz**: vsak vidi svojega voznika (telefon, ura, pot, sopotniki) oziroma kot voznik seznam svojih potnikov s kraji vstopa.
- Prvi registrirani uporabnik postane administrator; ostale lahko povišaš na strani *Uporabniki*.

## Algoritem razporejanja

Koda: `src/SputnikKVS.Core/Planning/RidePlanner.cs`, testi: `tests/SputnikKVS.Tests`.

1. Potnik je **združljiv** z vozilom, če je njegov kraj vstopa na poti vozila **pred** krajem izstopa in je želena ura (če je podana) znotraj tolerance dogodka od ure odhoda vozila.
2. Kapaciteta se preverja **po odsekih poti**: na odseku med dvema postankoma ne sme biti več potnikov kot mest. Tako lahko npr. en potnik izstopi v Kranju, drugi pa tam vstopi.
3. Najprej ostanejo **zaklenjene** (ročne) razporeditve, nato obstoječe veljavne razporeditve (da se ljudje ne premetavajo ob vsaki spremembi).
4. Preostali potniki se razporedijo od **najbolj omejenega** (najmanj možnih vozil) naprej. Vozilo se izbere po prednosti: isti voznik/ponudnik kot v drugi smeri → že delno zasedeno vozilo → najmanj prostih mest, ki še zadoščajo → najbližja ura.
5. Če ni prostega mesta, algoritem poišče **verigo premikov** (povečevalna pot, globina 4): nezaklenjenega potnika premakne v drugo vozilo, da se sprosti mesto.
6. Kdor ostane brez vozila, je izpisan s **razlogom**: ni vozila na relaciji ali so vsa ustrezna vozila polna.

Najprej se razporedi odhod, nato povratek (s prednostjo za istega voznika).

## Prijava in vloge (kot ostale aplikacije KVS)

- `Prijava:Nacin`: `Windows` (Kerberos/NTLM prek IIS, privzeto) ali `Obrazec` (ime in geslo domene, preverjeno v AD). Preklop: `nastavi-prijavo.ps1 -Nacin Windows|Obrazec` ali `PortalKVS\nastavi-prijavo-vse.ps1`.
- Vloge iz AD skupin v razdelku `Vloge`: **Uporabnik** (privzeto `KVS\Domain Users`) in **Skrbnik** (`KVS\SPUTNIK_Skrbniki`). Skrbnik vključuje Uporabnika.
- Uporabnik se ob prvi prijavi zapiše v tabelo `Users` (ime, e-pošta in telefon iz AD); telefon lahko popravi na strani *Moj profil*.
- Pravno obvestilo se potrdi ob prvi prijavi (in ob spremembi besedila). Prijave in spremembe se beležijo v `AuditLogs` (aplikacija nima pravic UPDATE/DELETE).
- Strani `/skupine`, `/ni-dostopa`, `/o-aplikaciji`, `/zdravje`.

## Tehnologija

- .NET 10 (LTS), ASP.NET Core Razor Pages, Negotiate (Windows) ali piškotek (obrazec)
- EF Core 10: SQL Server `SQLSRV\KVSSQL` (produkcija, migracije) ali SQLite (razvoj)
- Bootstrap 5, barve in videz KVS

## Zunanji uporabniki (Admin KVS)

Kot v Tržnici: uporabniki brez računa v domeni se prijavijo z e-pošto (ali uporabniškim imenom iz Admin KVS) in geslom.
Gesla, registracija, potrditev in vloge so v Admin KVS (portal `SPUTNIK`); Sputnik hrani le zapis uporabnika brez gesla.

- Vklop: `nastavi-adminkvs.ps1 -ApiKey <ključ> [-SmtpHost <relay>]` zapiše `AdminKvs`, `Smtp`, `App:Url` in nastavi `Prijava:Nacin = Obrazec`.
- Prijavno okno: `ime` ali `KVS\ime` = AD, e-pošta = Admin KVS (nato še AD, UPN). Povezava *Samodejna prijava (računalnik v domeni)* = `/prijava/windows` (Kerberos/NTLM, `Prijava:Windows`).
- Vloge na portalu SPUTNIK v Admin KVS: `Uporabnik`, `Skrbnik` (ali `Admin`). Uspešna prijava = vsaj Uporabnik.
- Strani: `/registracija`, `/pozabljeno-geslo` (povezavo pošlje Sputnik prek `Smtp`), `/ponastavi-geslo`, `/geslo` (obvezno, če Admin KVS zahteva menjavo začasnega gesla).
- Registracijo potrdi skrbnik v Admin KVS (*Ne-AD uporabniki → Čakajo*).

## Razvoj

```bash
dotnet run --project src/SputnikKVS.Web --launch-profile http
dotnet test
```

V okolju Development je `Prijava:Nacin = Razvoj`: obrazec sprejme vsako geslo, `admin` je Skrbnik (samo za preizkus brez domene; v produkciji se aplikacija s tem načinom ne zažene).

## Namestitev na lori

Podrobno: namestitvena stran (`docs/namestitev.html`). Na kratko:

| Datoteka | Kje | Namen |
|---|---|---|
| `sql/00_baza.sql` | SSMS na `SQLSRV\KVSSQL` | baza SputnikKVS |
| `sql/01_shema.sql` | SSMS na `SQLSRV\KVSSQL` | tabele (EF migracije, idempotentno) in pravice za `KVS\LORA$` |
| `sql/02_pocisti_staro_shemo.sql` | SSMS na `SQLSRV\KVSSQL` | samo če je bila prej zagnana shema prototipa (AspNet*); nato znova 01 |
| `nastavi-adminkvs.ps1` | PowerShell na lori | zunanji uporabniki prek Admin KVS (API ključ portala SPUTNIK), SMTP |
| `objavi.ps1` | PowerShell na lori | git pull, dotnet publish v `C:\inetpub\SputnikKVS` |
| `nastavi-ad-dns.ps1` | DC ali RSAT | skupina `SPUTNIK_Skrbniki`, CNAME `sputnik` → `lora.kvs.local` |
| `nastavi-iis.ps1` | PowerShell na lori | app pool, stran `https://lora:8461`, prijava, požarni zid |
| `nastavi-https.ps1` | PowerShell na lori | `https://sputnik.kvs.local` (443, SNI) |
| `nastavi-prijavo.ps1` | PowerShell na lori | način prijave Windows ali Obrazec |

Ob novi migraciji: `dotnet ef migrations script --idempotent`, rezultat vstavi v `sql/01_shema.sql` (pred razdelek s pravicami) in skripto ponovno zaženi.

## Omejitve trenutne verzije

- Ni e-poštnih obvestil (npr. ob spremembi razporeditve).
- Kraji so seznam imen brez koordinat: »na poti« pomeni, da je kraj vpisan med postanki vozila.
