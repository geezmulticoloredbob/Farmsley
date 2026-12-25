using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Farmsley.Tests.Web;

public partial class OfflinePageTests(FarmsleyAppFactory app) : IClassFixture<FarmsleyAppFactory>
{
    private const string KeepCopyScript = "<script type=\"module\" src=\"offline/keep-copy[^\"]*\\.js\"";

    [Theory]
    [InlineData("/offline/index.html", "text/html")]
    [InlineData("/offline/offline.css", "text/css")]
    [InlineData("/offline/offline.js", "text/javascript")]
    [InlineData("/offline/herd-copy.js", "text/javascript")]
    [InlineData("/offline/keep-copy.js", "text/javascript")]
    [InlineData("/offline/queue.js", "text/javascript")]
    [InlineData("/offline/forms.js", "text/javascript")]
    [InlineData("/offline/database.js", "text/javascript")]
    public async Task OfflineFiles_AreServedWithTheRightType_WithoutSigningIn(string path, string type)
    {
        var response = await app.CreateBrowser().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(type, response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task TheServiceWorker_SavesEveryFileTheOfflinePageUses()
    {
        var browser = app.CreateBrowser();
        var saved = await SavedPathsAsync(browser);
        var page = await browser.GetStringAsync("/offline/index.html");
        var used = PageFile().Matches(page).Select(m => m.Groups[1].Value).ToList();
        for (var i = 0; i < used.Count; i++)
        {
            if (!used[i].EndsWith(".js")) continue;
            var imported = ImportedFile().Matches(await browser.GetStringAsync(used[i])).Select(m => $"/offline/{m.Groups[1].Value}");
            used.AddRange(imported.Except(used).ToList());
        }

        Assert.Contains("/offline/database.js", used);
        Assert.Contains("/offline/index.html", saved);
        Assert.Empty(used.Except(saved));
    }

    [Fact]
    public async Task TheServiceWorker_SavesOnlyPublicFiles()
    {
        var browser = app.CreateBrowser();

        foreach (var path in await SavedPathsAsync(browser))
        {
            Assert.True(path.StartsWith("/offline/") || path == "/favicon.png", $"{path} shouldn't be saved on the phone");
            Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync(path)).StatusCode);
        }
    }

    [Fact]
    public async Task TheServiceWorkersVersion_MatchesItsFiles()
    {
        var browser = app.CreateBrowser();
        var content = new StringBuilder();
        foreach (var path in await SavedPathsAsync(browser))
        {
            var bytes = await browser.GetByteArrayAsync(path);
            content.Append(path).Append('\n');
            content.Append(path.EndsWith(".png") ? Convert.ToHexString(bytes) : Encoding.UTF8.GetString(bytes).ReplaceLineEndings("\n"));
        }
        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content.ToString())))[..12];

        var actual = Version().Match(await browser.GetStringAsync("/sw.js")).Groups[1].Value;

        Assert.True(expected == actual, $"The offline files changed, so phones need a new version: set VERSION in wwwroot/sw.js to '{expected}'.");
    }

    [Fact]
    public async Task SignedIn_ThePageKeepsAHerdCopy_AndLinksToTheOfflinePage()
    {
        var member = await app.LogInAsAsync(FarmsleyAppFactory.MemberEmail);

        var home = await member.GetStringAsync("/");

        Assert.Matches(KeepCopyScript, home);
        Assert.Matches("<a class=\"nav-link\" href=\"/offline/index.html\" target=\"_top\"", home);
    }

    [Fact]
    public async Task SignedOut_ThePageDoesNotTryToKeepAHerdCopy()
    {
        var login = await app.CreateBrowser().GetStringAsync("/Account/Login");

        Assert.DoesNotMatch(KeepCopyScript, login);
    }

    [Fact]
    public async Task TheReconnectScreen_LinksToTheOfflinePage()
    {
        var page = await app.CreateBrowser().GetStringAsync("/Account/Login");

        var reconnect = page[page.IndexOf("id=\"components-reconnect-modal\"", StringComparison.Ordinal)..];
        Assert.Contains("href=\"/offline/index.html\" target=\"_top\"", reconnect[..reconnect.IndexOf("</dialog>", StringComparison.Ordinal)]);
    }

    private static async Task<List<string>> SavedPathsAsync(HttpClient browser)
    {
        var worker = await browser.GetStringAsync("/sw.js");
        var page = OfflinePage().Match(worker).Groups[1].Value;
        var list = Shell().Match(worker).Groups[1].Value.Replace("OFFLINE_PAGE", $"'{page}'");
        var paths = Quoted().Matches(list).Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(paths);
        return paths;
    }

    [GeneratedRegex("(?:src|href)=\"(/[^\"]+\\.[a-z]+)\"")]
    private static partial Regex PageFile();

    [GeneratedRegex(@"from '\./([^']+)'")]
    private static partial Regex ImportedFile();

    [GeneratedRegex("const VERSION = '([^']+)'")]
    private static partial Regex Version();

    [GeneratedRegex("const OFFLINE_PAGE = '([^']+)'")]
    private static partial Regex OfflinePage();

    [GeneratedRegex(@"const SHELL = \[(.*?)\]", RegexOptions.Singleline)]
    private static partial Regex Shell();

    [GeneratedRegex("'([^']+)'")]
    private static partial Regex Quoted();
}
