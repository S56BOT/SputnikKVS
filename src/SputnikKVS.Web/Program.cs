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
    builder.Services.AddAuthentication(PrijavaNastavitve.Shema).AddCookie(PrijavaNastavitve.Shema, o =>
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
        var izjema = pot.StartsWith("/pravno", StringComparison.OrdinalIgnoreCase)
                     || pot.StartsWith("/odjava", StringComparison.OrdinalIgnoreCase)
                     || pot.StartsWith("/zdravje", StringComparison.OrdinalIgnoreCase)
                     || pot.StartsWith("/lib/", StringComparison.OrdinalIgnoreCase)
                     || pot.StartsWith("/css/", StringComparison.OrdinalIgnoreCase)
                     || pot.StartsWith("/js/", StringComparison.OrdinalIgnoreCase)
                     || pot.EndsWith(".svg") || pot.EndsWith(".webp") || pot.EndsWith(".ico");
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
