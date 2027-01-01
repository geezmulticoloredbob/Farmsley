using System.Globalization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Farmsley.Web;
using Farmsley.Web.Components;
using Farmsley.Web.Components.Account;
using Farmsley.Web.Data;
using Farmsley.Web.Services;
using Farmsley.Web.Services.Backups;
using Farmsley.Web.Services.Offline;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<IdentityRedirectManager>();
builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = IdentityConstants.ApplicationScheme;
        options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
    })
    .AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(options => options.Events.OnSigningIn = PasskeySignIn.ApplyAsync);
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.OnRefreshingPrincipal = StrongSignIn.KeepMethodAsync);
builder.Services.AddAuthorization(StrongSignIn.AddAdminPolicy);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
// Blazor Server components should create a short-lived DbContext per operation via the factory;
// the factory registration also provides a scoped ApplicationDbContext for Identity.
builder.Services.AddDbContextFactory<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

// Azure App Service sets WEBSITE_SITE_NAME. There the database lives on /home, which is a network file share.
var onAppService = !string.IsNullOrEmpty(builder.Configuration["WEBSITE_SITE_NAME"]);

// Sign-in cookies are encrypted with data-protection keys; lose the keys and everyone is signed out. On the server,
// keep them in a "keys" folder next to the database so they survive restarts and redeploys and get backed up with it.
// Locally, ASP.NET's default location is fine. DataProtection:KeysFolder overrides either way.
var keysFolder = builder.Configuration["DataProtection:KeysFolder"]
    ?? (onAppService && SqliteDataFolder.FolderOf(connectionString) is { } dataFolder ? Path.Combine(dataFolder, "keys") : null);
if (keysFolder is not null)
{
    builder.Services.AddDataProtection()
        .SetApplicationName("Farmsley")
        .PersistKeysToFileSystem(new DirectoryInfo(keysFolder));
}

// Backups (database + sign-in keys in one zip) go to Backup:ContainerUri (Blob Storage) or Backup:Folder.
// Neither set, as when running locally, means no backups.
if (BackupStores.FromConfiguration(builder.Configuration) is { } backupStore && SqliteDataFolder.FolderOf(connectionString) is not null)
{
    var databasePath = Path.GetFullPath(new SqliteConnectionStringBuilder(connectionString).DataSource);
    builder.Services.AddSingleton(backupStore);
    builder.Services.AddSingleton(sp => new BackupService(
        backupStore, databasePath, keysFolder, sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<BackupService>>()));
    builder.Services.AddHostedService<DailyBackup>();
}

builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = true;
        options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
        // Five wrong passwords in a row locks the account for 15 minutes, to slow down password guessing.
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.AddSingleton<IEmailSender<ApplicationUser>, IdentityNoOpEmailSender>();

builder.Services.AddTransient<IStartupFilter, SecurityHeaders>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<HerdService>();
builder.Services.AddScoped<OfflineHerd>();
builder.Services.AddScoped<OfflineSync>();
builder.Services.AddScoped<DashboardItems>();

// /healthz answers "Healthy" when the app is running and can reach its database (for uptime checks and Azure's health check).
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

var app = builder.Build();

// Dates and numbers read the Australian way ("30 Nov 2026") whatever the server's own region is set to.
var farmCulture = CultureInfo.GetCultureInfo("en-AU");
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = farmCulture;

// Keep the database schema current on startup so a fresh checkout just runs,
// and create any configured accounts (registration is invite-only).
SqliteDataFolder.EnsureExists(connectionString);
// Back up before anything touches the database. A deploy restarts the app with the new version, so this is the
// "backup before every deploy": it holds the data exactly as the previous version left it, before any new migration.
if (app.Services.GetService<BackupService>() is { } backups)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
    await backups.TryRunAsync("startup", timeout.Token);
}
// On a network share, use SQLite's classic journal rather than WAL (see SqliteJournal). Database:JournalMode overrides.
var journalMode = app.Configuration["Database:JournalMode"] ?? (onAppService ? "delete" : null);
if (journalMode is not null)
{
    var mode = SqliteJournal.SetMode(connectionString, journalMode);
    app.Logger.LogInformation("SQLite journal mode is {Mode}", mode);
}
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.Migrate();
    await IdentitySeeder.SeedAsync(scope.ServiceProvider, app.Configuration);
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new(farmCulture),
    SupportedCultures = [farmCulture],
    SupportedUICultures = [farmCulture],
});

app.UseAntiforgery();

// Not /health: that is the health records page.
app.MapHealthChecks("/healthz").AllowAnonymous();
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// Add additional endpoints required by the Identity /Account Razor components.
app.MapAdditionalIdentityEndpoints();

// What the phone uses to work offline (see Services/Offline).
app.MapOfflineApi();

app.Run();
