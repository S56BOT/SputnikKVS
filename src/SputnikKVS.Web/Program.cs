using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.WebEncoders;
using SputnikKVS.Web.Auth;
using SputnikKVS.Web.Data;
using SputnikKVS.Web.Services;

var sl = CultureInfo.GetCultureInfo("sl-SI");
CultureInfo.DefaultThreadCurrentCulture = sl;
CultureInfo.DefaultThreadCurrentUICulture = sl;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;

// ---------- Baza: SQL Server (SQLSRV\KVSSQL); SQLite samo za razvoj ----------
var provider = cfg["Database:Provider"] ?? "SqlServer";
var connectionString = cfg.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Manjka ConnectionStrings:Default.");
builder.Services.AddDbContext<AppDbContext>(o =>
{
    if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase)) o.UseSqlite(connectionString);
    else o.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure());
});

// ---------- Prijava kot v ostalih aplikacijah KVS ----------
// "Windows" = Kerberos/NTLM prek IIS, "Obrazec" = ime in geslo domene (preverjeno v AD). Vloge iz AD skupin (razdelek "Vloge").
var prijava = PrijavaNastavitve.Iz(cfg);
if (prijava.Razvoj && !builder.Environment.IsDevelopment())
    throw new InvalidOperationException("Prijava:Nacin = Razvoj je dovoljen samo v okolju Development.");
PravnoObvestilo.Nastavi(cfg);
builder.Services.AddSingleton(prijava);
if (prijava.Obrazec)
{
    var avt = builder.Services.AddAuthentication(PrijavaNastavitve.Shema);
    // Samodejna prijava (računalnik v domeni): /prijava/windows izzove Negotiate, nato isti piškotek.
    if (prijava.SamodejnaWindows) avt.AddNegotiate();
    avt.AddCookie(PrijavaNastavitve.Shema, o =>
    {
        o.Cookie.Name = "SputnikKVS.Prijava";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromHours(prijava.Ur);
        o.SlidingExpiration = true;
        o.LoginPath = "/prijava";
        o.LogoutPath = "/odjava";
        o.AccessDeniedPath = "/ni-dostopa";
    });
    builder.Services.AddSingleton<ZaklepPrijave>();
    if (prijava.Razvoj) builder.Services.AddSingleton<IPreverjanjeGesla, PreverjanjeRazvoj>();
    else builder.Services.AddSingleton<IPreverjanjeGesla, PreverjanjeAd>();
}
else
{
    builder.Services.AddAuthentication(NegotiateDefaults.AuthenticationScheme).AddNegotiate();
}
// Ključi piškotkov v mapi »kljuci« (ostanejo ob ponovnem zagonu in objavi).
var kljuci = builder.Services.AddDataProtection().SetApplicationName("SputnikKVS")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "kljuci")));
if (OperatingSystem.IsWindows()) kljuci.ProtectKeysWithDpapi(protectToLocalMachine: true);

// Zunanji uporabniki (brez računa v domeni) prek Admin KVS, kot v Tržnici: samo pri načinu Obrazec.
builder.Services.AddAdminKvs(cfg);
builder.Services.AddSingleton(cfg.GetSection("Smtp").Get<SmtpNastavitve>() ?? new SmtpNastavitve());
builder.Services.AddSingleton<Eposta>();

builder.Services.AddTransient<IClaimsTransformation, VlogeIzAd>();
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    .AddPolicy(Politike.Uporaba, p => p.RequireRole(Vloge.Uporabnik))
    .AddPolicy(Politike.Skrbnistvo, p => p.RequireRole(Vloge.Skrbnik));

builder.Services.AddRazorPages(o =>
{
    o.Conventions.AuthorizeFolder("/", Politike.Uporaba);
    o.Conventions.AuthorizeFolder("/Admin", Politike.Skrbnistvo);
    o.Conventions.AllowAnonymousToPage("/Prijava");
    o.Conventions.AllowAnonymousToPage("/Error");
    o.Conventions.AllowAnonymousToPage("/Registracija");
    o.Conventions.AllowAnonymousToPage("/PozabljenoGeslo");
    o.Conventions.AllowAnonymousToPage("/PonastaviGeslo");
    o.Conventions.AuthorizePage("/Geslo");
    // Prijavljen, a morda brez vloge:
    o.Conventions.AuthorizePage("/NiDostopa");
    o.Conventions.AuthorizePage("/Skupine");
    o.Conventions.AuthorizePage("/Pravno");
    o.Conventions.AuthorizePage("/OAplikaciji");
});

builder.Services.AddScoped<TransportService>();
builder.Services.AddScoped<Dnevnik>();
builder.Services.AddSingleton<SinhronizacijaUporabnikov>();
// Šumniki v HTML brez kodiranja v &#x...;
builder.Services.Configure<WebEncoderOptions>(o => o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

var app = builder.Build();

if (app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<AdminKvsSettings>>().Value.Enabled && !prijava.Obrazec)
    app.Logger.LogWarning("AdminKvs je nastavljen, Prijava:Nacin pa ni Obrazec: zunanji uporabniki se ne morejo prijaviti.");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (db.Database.IsSqlServer())
    {
        // Shemo namesti skrbnik SQL s sql/01_shema.sql; aplikacija (KVS\LORA$) nima pravic DDL.
        if (cfg.GetValue("App:MigrateOnStartup", false)) db.Database.Migrate();
    }
    else
    {
        db.Database.EnsureCreated();
    }
}

app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(sl),
    SupportedCultures = [sl],
    SupportedUICultures = [sl],
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
// 403 (ni vloge) → skupna stran »Ni dostopa«
app.Use(async (http, next) =>
{
    await next();
    if (http.Response.StatusCode == StatusCodes.Status403Forbidden && !http.Response.HasStarted)
        http.Response.Redirect($"{http.Request.PathBase}/ni-dostopa?ReturnUrl={Uri.EscapeDataString(http.Request.Path + http.Request.QueryString)}");
});
app.UseAuthentication();

// Uporabnik v bazi (ime, e-pošta in telefon iz AD) in potrditev pravnega obvestila ob prvi prijavi.
app.Use(async (http, next) =>
{
    if (http.User.Identity?.IsAuthenticated == true)
    {
        var db = http.RequestServices.GetRequiredService<AppDbContext>();
        await http.RequestServices.GetRequiredService<SinhronizacijaUporabnikov>()
            .ZagotoviAsync(http, db, http.RequestServices.GetRequiredService<Dnevnik>());

        var pot = http.Request.Path.Value ?? "";
        var staticno = pot.StartsWith("/lib/", StringComparison.OrdinalIgnoreCase)
                       || pot.StartsWith("/css/", StringComparison.OrdinalIgnoreCase)
                       || pot.StartsWith("/js/", StringComparison.OrdinalIgnoreCase)
                       || pot.EndsWith(".svg") || pot.EndsWith(".webp") || pot.EndsWith(".ico");
        // Začasno geslo iz Admin KVS: najprej menjava gesla.
        if (http.User.HasClaim(c => c.Type == PrijavaPiskotek.TipMenjavaGesla) && !staticno
            && !pot.StartsWith("/geslo", StringComparison.OrdinalIgnoreCase)
            && !pot.StartsWith("/odjava", StringComparison.OrdinalIgnoreCase)
            && !pot.StartsWith("/zdravje", StringComparison.OrdinalIgnoreCase))
        {
            http.Response.Redirect($"{http.Request.PathBase}/geslo?ReturnUrl={Uri.EscapeDataString(pot + http.Request.QueryString)}");
            return;
        }
        var izjema = pot.StartsWith("/pravno", StringComparison.OrdinalIgnoreCase)
                     || pot.StartsWith("/odjava", StringComparison.OrdinalIgnoreCase)
                     || pot.StartsWith("/zdravje", StringComparison.OrdinalIgnoreCase)
                     || pot.StartsWith("/geslo", StringComparison.OrdinalIgnoreCase)
                     || staticno;
        if (!izjema && HttpMethods.IsGet(http.Request.Method))
        {
            var id = TrenutniUporabnik.Id(http.User);
            var potrjeno = await db.Users.Where(u => u.Id == id).Select(u => u.PravnoPotrjeno).FirstOrDefaultAsync();
            if (potrjeno != PravnoObvestilo.Razlicica)
            {
                http.Response.Redirect($"{http.Request.PathBase}/pravno?ReturnUrl={Uri.EscapeDataString(pot + http.Request.QueryString)}");
                return;
            }
        }
    }
    await next();
});

app.UseAuthorization();

app.MapStaticAssets().AllowAnonymous();
app.MapRazorPages().WithStaticAssets();
app.MapGet("/zdravje", () => "OK").AllowAnonymous();
if (prijava.SamodejnaWindows)
{
    // Kerberos/NTLM (IIS Windows Authentication), nato piškotek z vlogami iz AD skupin kot pri vpisu gesla.
    app.MapGet("/prijava/windows", async (HttpContext http, IConfiguration config, Dnevnik dnevnik, AppDbContext db, string? returnUrl) =>
    {
        var r = await http.AuthenticateAsync(NegotiateDefaults.AuthenticationScheme);
        if (!r.Succeeded || r.Principal?.Identity?.IsAuthenticated != true)
            return Results.Challenge(null, [NegotiateDefaults.AuthenticationScheme]);
        var p = r.Principal;
        var ime = p.Identity!.Name!;
        var vloge = VlogeIzAd.VlogeZa(config, ime, s => VlogeIzAd.JeVSkupini(p, s));
        await PrijavaPiskotek.PrijaviAsync(http, ime, vloge, VlogeIzAd.Skupine(p));
        dnevnik.Zapisi(ime.ToLowerInvariant(), "Prijava", "Uporabnik", ime.ToLowerInvariant(), null,
            $"samodejna prijava Windows ({http.Connection.RemoteIpAddress}), vloga {(vloge.Count > 0 ? Vloge.Hierarhija[vloge.Count - 1].Naziv : "brez")}");
        await db.SaveChangesAsync();
        return Results.LocalRedirect(PrijavaPiskotek.JeLokalno(returnUrl) ? returnUrl! : $"{http.Request.PathBase}/");
    }).AllowAnonymous();
}

app.MapGet("/odjava", async (HttpContext http, Dnevnik dnevnik, AppDbContext db) =>
{
    if (http.User.Identity?.IsAuthenticated == true)
    {
        dnevnik.Zapisi(TrenutniUporabnik.Id(http.User), "Odjava", "Uporabnik", TrenutniUporabnik.Id(http.User), null, null);
        await db.SaveChangesAsync();
    }
    if (prijava.Obrazec)
    {
        await http.SignOutAsync(PrijavaNastavitve.Shema);
        return Results.Redirect("prijava?odjavljen=1");
    }
    return Results.Redirect("./"); // pri Windows prijavi odjava ni mogoča (prijava je Windows seja)
}).AllowAnonymous();

app.Run();

public partial class Program;
