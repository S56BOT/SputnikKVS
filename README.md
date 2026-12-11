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

## Tehnologija

- .NET 10 (LTS), ASP.NET Core Razor Pages, ASP.NET Core Identity
- EF Core 10: SQL Server (produkcija, migracije) ali SQLite (razvoj)
- Bootstrap 5

## Zagon

```bash
dotnet run --project src/SputnikKVS.Web
```

Odpri izpisani naslov, ustvari račun (prvi je administrator), na strani **Kraji** dodaj kraje, nato **Razpiši dogodek**.

Testi:

```bash
dotnet test
```

## Namestitev (SQL Server SQLSRV\KVSSQL + IIS)

Privzeta produkcijska baza je `SputnikKVS` na `SQLSRV\KVSSQL` (Windows avtentikacija). Za razvoj `appsettings.Development.json` uporablja SQLite.

| Datoteka | Kje | Namen |
|---|---|---|
| `deploy/sql/00_baza.sql` | SSMS, sysadmin | ustvari bazo |
| `deploy/sql/01_shema.sql` | SSMS, sysadmin | shema (EF migracije, idempotentno) |
| `deploy/sql/02_pravice.sql` | SSMS, sysadmin | login za računalniški račun spletnega strežnika, db_datareader + db_datawriter |
| `deploy/iis/namesti_iis.ps1` | PowerShell (admin) na spletnem strežniku | aplikacijski bazen in spletno mesto |
| `deploy/iis/objavi.ps1` | PowerShell z .NET 10 SDK | build + kopiranje nove verzije |

Aplikacija na SQL Serverju sama ne spreminja sheme (`Database:AutoMigrate=false`). Ob novi migraciji: `dotnet ef migrations script --idempotent -o deploy/sql/01_shema.sql` in ponovno zaženi skripto.

## Omejitve trenutne verzije

- Ni e-poštnih obvestil (npr. ob spremembi razporeditve).
- Prijava je z lokalnimi računi (e-pošta + geslo), ne z AD/Windows prijavo.
- Kraji so seznam imen brez koordinat: »na poti« pomeni, da je kraj vpisan med postanki vozila.
