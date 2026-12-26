using Farmsley.Web.Data;
using Farmsley.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Farmsley.Tests.Web;

public sealed class OfflineBrowserFixture : IAsyncLifetime
{
    private IPlaywright playwright = null!;

    public FarmsleyAppFactory App { get; } = new();
    public IBrowser Browser { get; private set; } = null!;
    public string Url { get; private set; } = "";

    public async Task InitializeAsync()
    {
        App.UseKestrel(0);
        App.StartServer();
        Url = $"http://localhost:{App.ClientOptions.BaseAddress.Port}";
        playwright = await Playwright.CreateAsync();
        Browser = await playwright.Chromium.LaunchAsync(new() { Channel = "chrome" });
    }

    public async Task DisposeAsync()
    {
        if (Browser is not null) await Browser.DisposeAsync();
        playwright?.Dispose();
        await App.DisposeAsync();
    }

    public ApplicationDbContext CreateContext() =>
        App.Services.GetRequiredService<IDbContextFactory<ApplicationDbContext>>().CreateDbContext();
}

public class OfflineBrowserTests(OfflineBrowserFixture fixture) : IClassFixture<OfflineBrowserFixture>, IAsyncLifetime
{
    private const string Token = "**/api/offline/token";
    private const string Sync = "**/api/offline/sync";

    private readonly string id = Guid.NewGuid().ToString("N")[..8];
    private IBrowserContext phone = null!;
    private IPage page = null!;
    private int creek;
    private int hill;
    private List<int> animals = [];

    private string Tag(int number) => $"{id}-{number}";

    public async Task InitializeAsync()
    {
        await using (var db = fixture.CreateContext())
        {
            var active = await db.Statuses.SingleAsync(s => s.Name == "Active");
            var from = new Paddock { Name = $"Creek {id}" };
            var to = new Paddock { Name = $"Hill {id}" };
            var herd = Enumerable.Range(1, 3)
                .Select(n => new Animal { TagNumber = Tag(n), Class = AnimalClass.Cow, StatusId = active.Id, CurrentPaddock = from })
                .ToList();
            db.Add(to);
            db.AddRange(herd);
            await db.SaveChangesAsync();
            (creek, hill, animals) = (from.Id, to.Id, herd.Select(a => a.Id).ToList());
        }

        phone = await fixture.Browser.NewContextAsync(new() { BaseURL = fixture.Url, ViewportSize = new() { Width = 390, Height = 844 } });
        phone.SetDefaultTimeout(15_000);
        page = await phone.NewPageAsync();
        await LogInAsync();
        await OpenOfflinePageAsync();
    }

    public async Task DisposeAsync() => await phone.DisposeAsync();

    [Fact]
    public async Task WithNoSignal_AnyPageShowsTheHerdLookup()
    {
        await phone.SetOfflineAsync(true);

        await page.GotoAsync("/animals");
        await page.FillAsync("#search", Tag(2));

        await Assertions.Expect(page.Locator("#results a")).ToHaveCountAsync(1);
        await Assertions.Expect(page.Locator("#connection")).ToContainTextAsync("No signal");
    }

    [Fact]
    public async Task ATreatmentRecordedOffline_ShowsStraightAway_ThenSyncsWhenSignalReturns()
    {
        await phone.SetOfflineAsync(true);
        await RecordTreatmentAsync(animals[0], "Ivomec");

        await Assertions.Expect(page.Locator("#view .alert")).ToContainTextAsync("Do not send to slaughter");
        await Assertions.Expect(page.Locator("#waiting")).ToHaveTextAsync("1 waiting to sync");
        await page.ReloadAsync();
        await Assertions.Expect(page.Locator("#waiting")).ToHaveTextAsync("1 waiting to sync");
        Assert.Empty(await TreatmentsAsync());

        await phone.SetOfflineAsync(false);

        await Assertions.Expect(page.Locator("#waiting")).ToBeHiddenAsync();
        var saved = Assert.Single(await TreatmentsAsync());
        Assert.Equal((animals[0], "Ivomec", HealthRecordType.Drench, "5 mL", 3650, "Sam", "Note", new DateOnly(2026, 11, 2)),
            (saved.AnimalId, saved.Product, saved.Type, saved.Dose, saved.WithholdingDays, saved.AdministeredBy, saved.Notes, saved.Date));
        await Assertions.Expect(page.Locator("#view .alert")).ToContainTextAsync("Do not send to slaughter");
    }

    [Fact]
    public async Task AWholePaddockMovedOffline_MovesEveryAnimalOnce()
    {
        await phone.SetOfflineAsync(true);
        await GoToAsync("#move-paddock");
        await page.SelectOptionAsync("[name=paddock]", creek.ToString());
        await page.SelectOptionAsync("[name=to]", hill.ToString());
        await page.ClickAsync("text=Save for 3 animals");
        await Assertions.Expect(page.Locator("#waiting")).ToHaveTextAsync("3 waiting to sync");
        await GoToAsync($"#animal-{animals[1]}");
        await Assertions.Expect(page.Locator("#view dl")).ToContainTextAsync($"Hill {id} (waiting to sync)");

        await phone.SetOfflineAsync(false);

        await Assertions.Expect(page.Locator("#waiting")).ToBeHiddenAsync();
        await using var db = fixture.CreateContext();
        Assert.Equal(3, await db.Animals.CountAsync(a => animals.Contains(a.Id) && a.CurrentPaddockId == hill));
        Assert.Equal(3, await db.Movements.CountAsync(m => animals.Contains(m.AnimalId) && m.FromPaddockId == creek && m.ToPaddockId == hill));
    }

    [Fact]
    public async Task IfTheAnswerIsLostOnTheWayBack_TheEntryIsKept_AndNotSavedTwice()
    {
        var lost = 0;
        await page.RouteAsync(Sync, async route =>
        {
            await route.FetchAsync();
            lost++;
            await route.AbortAsync();
        });
        await RecordTreatmentAsync(animals[0], "Ivomec");
        await Assertions.Expect(page.Locator("#connection")).ToContainTextAsync("No signal");
        Assert.True(lost > 0);
        await Assertions.Expect(page.Locator("#waiting")).ToHaveTextAsync("1 waiting to sync");
        Assert.Single(await TreatmentsAsync());

        await page.UnrouteAsync(Sync);
        await page.ReloadAsync();

        await Assertions.Expect(page.Locator("#waiting")).ToBeHiddenAsync();
        Assert.Single(await TreatmentsAsync());
    }

    [Fact]
    public async Task IfSignalDropsAfterSyncing_TheWithholdingWarningStays()
    {
        await phone.SetOfflineAsync(true);
        await RecordTreatmentAsync(animals[0], "Ivomec");
        await page.RouteAsync("**/api/offline/herd", route => route.AbortAsync());
        await phone.SetOfflineAsync(false);

        await Assertions.Expect(page.Locator("#waiting")).ToBeHiddenAsync();
        await page.ReloadAsync();

        await Assertions.Expect(page.Locator("#view .alert")).ToContainTextAsync("Do not send to slaughter");
    }

    [Fact]
    public async Task ARefusedEntry_StaysOnThePhoneWithTheReason_AndDoesNotHoldUpOthers()
    {
        await phone.SetOfflineAsync(true);
        await RecordMoveAsync(animals[0], hill);
        await RecordTreatmentAsync(animals[1], "Ivomec");
        await using (var db = fixture.CreateContext())
        {
            await db.Paddocks.Where(p => p.Id == hill).ExecuteDeleteAsync();
        }

        await phone.SetOfflineAsync(false);

        await Assertions.Expect(page.Locator("#waiting")).ToHaveTextAsync("1 couldn’t sync");
        Assert.Single(await TreatmentsAsync());
        await GoToAsync("#waiting");
        await Assertions.Expect(page.Locator("#view .warning")).ToHaveTextAsync($"{Tag(1)}: That paddock no longer exists.");
    }

    [Fact]
    public async Task ADeletedEntry_IsNeverSent()
    {
        await phone.SetOfflineAsync(true);
        await RecordTreatmentAsync(animals[0], "Mistake");
        await RecordTreatmentAsync(animals[0], "Ivomec");
        page.Dialog += (_, dialog) => dialog.AcceptAsync();
        await GoToAsync("#waiting");

        await page.Locator(".group", new() { HasText = "Mistake" }).GetByRole(AriaRole.Button, new() { Name = "Delete" }).ClickAsync();
        await Assertions.Expect(page.Locator("#waiting")).ToHaveTextAsync("1 waiting to sync");
        await phone.SetOfflineAsync(false);

        await Assertions.Expect(page.Locator("#waiting")).ToBeHiddenAsync();
        Assert.Equal("Ivomec", Assert.Single(await TreatmentsAsync()).Product);
    }

    [Fact]
    public async Task WhenSignInRunsOut_EntriesWait_AndTheFullAppSyncsThemAfterLoggingIn()
    {
        await phone.ClearCookiesAsync();
        await RecordTreatmentAsync(animals[0], "Ivomec");
        await Assertions.Expect(page.Locator("#connection")).ToContainTextAsync("logged out");
        await Assertions.Expect(page.Locator("#waiting")).ToHaveTextAsync("1 waiting to sync");

        await phone.RouteAsync(Token, route => route.AbortAsync());
        await LogInAsync();
        await Assertions.Expect(page.Locator("#waiting-to-sync")).ToHaveTextAsync("1 waiting to sync");
        await phone.UnrouteAsync(Token);
        await page.ReloadAsync();

        await Assertions.Expect(page.Locator("#waiting-to-sync")).ToBeHiddenAsync();
        await EventuallyAsync(async () => (await TreatmentsAsync()).Count == 1);
    }

    [Fact]
    public async Task LoggingOut_WarnsAboutUnsyncedEntries_AndCanBeCancelled()
    {
        await phone.RouteAsync(Token, route => route.AbortAsync());
        await RecordTreatmentAsync(animals[0], "Ivomec");
        await page.GotoAsync("/");
        await Assertions.Expect(page.Locator("#waiting-to-sync")).ToBeVisibleAsync();
        var warnings = new List<string>();
        var accept = false;
        page.Dialog += async (_, dialog) =>
        {
            warnings.Add(dialog.Message);
            await (accept ? dialog.AcceptAsync() : dialog.DismissAsync());
        };

        await LogOutAsync(() => warnings.Count == 1);
        Assert.Contains("1 entry hasn’t synced yet", warnings[0]);
        await page.GotoAsync("/offline/index.html");
        await Assertions.Expect(page.Locator("#waiting")).ToHaveTextAsync("1 waiting to sync");

        accept = true;
        await page.GotoAsync("/");
        await LogOutAsync(() => warnings.Count == 2);
        await page.WaitForURLAsync("**/Account/Login**");
        await page.GotoAsync("/offline/index.html");
        await Assertions.Expect(page.Locator("#copied")).ToContainTextAsync("no copy of the herd");
        await Assertions.Expect(page.Locator("#waiting")).ToBeHiddenAsync();
    }

    [Fact]
    public async Task LoggingOut_StillWorks_IfThePageReplacesTheLogoutFormMeanwhile()
    {
        await phone.RouteAsync(Token, route => route.AbortAsync());
        await RecordTreatmentAsync(animals[0], "Ivomec");
        var asked = false;
        page.Console += (_, message) => asked |= message.Text == "asked";
        await page.GotoAsync("/");
        await Assertions.Expect(page.Locator("#waiting-to-sync")).ToBeVisibleAsync();
        await page.EvaluateAsync("""
            () => {
                window.confirm = () => {
                    console.log('asked');
                    document.querySelector('form[action="Account/Logout"]').remove();
                    return true;
                };
            }
            """);

        await LogOutAsync(() => asked);

        await page.WaitForURLAsync("**/Account/Login**");
    }

    [Fact]
    public async Task AHalfFilledForm_SurvivesSignalReturning()
    {
        await phone.SetOfflineAsync(true);
        await GoToAsync($"#treat-{animals[0]}");
        await page.FillAsync("[name=product]", "Half typed");

        await phone.SetOfflineAsync(false);

        await Assertions.Expect(page.Locator("#connection")).ToContainTextAsync("up to date");
        Assert.Equal("Half typed", await page.InputValueAsync("[name=product]"));
    }

    [Fact]
    public async Task ACopySavedByTheOlderVersion_IsKept()
    {
        var other = await phone.NewPageAsync();
        await phone.RouteAsync("**/api/offline/herd", route => route.AbortAsync());
        await page.GotoAsync("/manifest.webmanifest");
        await other.GotoAsync("/manifest.webmanifest");
        await other.EvaluateAsync("""
            () => new Promise((resolve, reject) => {
                const read = indexedDB.open('farmsley');
                read.onsuccess = () => {
                    const get = read.result.transaction('copies').objectStore('copies').get('herd');
                    get.onsuccess = () => {
                        read.result.close();
                        indexedDB.deleteDatabase('farmsley').onsuccess = () => {
                            const old = indexedDB.open('farmsley', 1);
                            old.onupgradeneeded = () => old.result.createObjectStore('copies').put(get.result, 'herd');
                            old.onsuccess = () => { old.result.close(); resolve(); };
                            old.onerror = () => reject(old.error);
                        };
                    };
                };
            })
            """);

        await phone.SetOfflineAsync(true);
        await page.GotoAsync("/offline/index.html");
        await RecordTreatmentAsync(animals[0], "Ivomec");

        await Assertions.Expect(page.Locator("#waiting")).ToHaveTextAsync("1 waiting to sync");
    }

    private async Task LogInAsync()
    {
        await page.GotoAsync("/Account/Login");
        await page.FillAsync("[name='Input.Email']", FarmsleyAppFactory.MemberEmail);
        await page.FillAsync("[name='Input.Password']", FarmsleyAppFactory.Password);
        await TapUntilAsync(page.Locator("button.btn-primary[type=submit]"), () => page.Url == $"{fixture.Url}/");
        await page.WaitForFunctionAsync("() => navigator.serviceWorker.controller !== null");
    }

    private async Task LogOutAsync(Func<bool> worked)
    {
        await page.SetViewportSizeAsync(1200, 844);
        await TapUntilAsync(page.GetByRole(AriaRole.Button, new() { Name = "Logout" }), worked);
    }

    private static async Task TapUntilAsync(ILocator button, Func<bool> worked)
    {
        for (var tap = 0; tap < 3 && !worked(); tap++)
        {
            try
            {
                await button.ClickAsync(new() { NoWaitAfter = true, Timeout = 5000 });
            }
            catch (TimeoutException)
            {
                break;
            }
            for (var i = 0; i < 50 && !worked(); i++) await Task.Delay(100);
        }
        Assert.True(worked(), "Tapping the button did nothing.");
    }

    private async Task OpenOfflinePageAsync()
    {
        await page.GotoAsync("/offline/index.html");
        await Assertions.Expect(page.Locator("#connection")).ToContainTextAsync("up to date");
    }

    private Task GoToAsync(string hash) => page.EvaluateAsync("hash => { location.hash = hash; }", hash);

    private async Task RecordTreatmentAsync(int animalId, string product)
    {
        await GoToAsync($"#treat-{animalId}");
        await page.SelectOptionAsync("[name=type]", "Drench");
        await page.FillAsync("[name=product]", product);
        await page.FillAsync("[name=dose]", "5 mL");
        await page.FillAsync("[name=withholding]", "3650");
        await page.FillAsync("[name=administeredBy]", "Sam");
        await page.FillAsync("[name=date]", "2026-11-02");
        await page.FillAsync("[name=notes]", "Note");
        await SaveAsync();
    }

    private async Task RecordMoveAsync(int animalId, int paddockId)
    {
        await GoToAsync($"#move-{animalId}");
        await page.SelectOptionAsync("[name=to]", paddockId.ToString());
        await SaveAsync();
    }

    private async Task SaveAsync()
    {
        await page.ClickAsync("form button");
        await Assertions.Expect(page.Locator("#notice")).ToContainTextAsync("Saved on this phone");
    }

    private async Task<List<HealthRecord>> TreatmentsAsync()
    {
        await using var db = fixture.CreateContext();
        return await db.HealthRecords.Where(h => animals.Contains(h.AnimalId)).ToListAsync();
    }

    private static async Task EventuallyAsync(Func<Task<bool>> check)
    {
        for (var i = 0; i < 60 && !await check(); i++) await Task.Delay(250);
        Assert.True(await check());
    }
}
