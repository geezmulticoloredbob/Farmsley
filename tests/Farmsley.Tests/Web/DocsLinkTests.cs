using System.Text.RegularExpressions;

namespace Farmsley.Tests.Web;

public partial class DocsLinkTests
{
    private static readonly string Root = FindRoot();

    public static TheoryData<string> Documents()
    {
        var documents = new TheoryData<string>();
        documents.Add("README.md");
        foreach (var path in Directory.GetFiles(Path.Combine(Root, "docs"), "*.md"))
        {
            documents.Add(Path.GetRelativePath(Root, path).Replace('\\', '/'));
        }
        return documents;
    }

    [Theory]
    [MemberData(nameof(Documents))]
    public void Links_PointAtFilesAndHeadingsThatExist(string document)
    {
        var folder = Path.GetDirectoryName(Path.Combine(Root, document))!;
        var broken = new List<string>();

        foreach (var link in LinksIn(File.ReadAllText(Path.Combine(Root, document))))
        {
            var (path, anchor) = link.IndexOf('#') is var hash and >= 0 ? (link[..hash], link[(hash + 1)..]) : (link, "");
            var target = path.Length == 0 ? Path.Combine(Root, document) : Path.GetFullPath(Path.Combine(folder, Uri.UnescapeDataString(path)));
            if (!File.Exists(target) && !Directory.Exists(target))
            {
                broken.Add($"{link}: no such file");
            }
            else if (anchor.Length > 0 && !(target.EndsWith(".md") && HeadingsIn(File.ReadAllText(target)).Contains(anchor)))
            {
                broken.Add($"{link}: no such heading");
            }
        }

        Assert.Empty(broken);
    }

    [Fact]
    public void Readme_LinksToTheOfflineGuide()
    {
        Assert.Contains("docs/offline.md", LinksIn(File.ReadAllText(Path.Combine(Root, "README.md"))));
    }

    [Fact]
    public void Headings_BecomeAnchorsTheWayGitHubMakesThem()
    {
        Assert.Equal(["somethings-not-right", "flight-mode-checklist", "restore-a-backup-on-the-server"],
            HeadingsIn("## Something's not right\n### Flight mode checklist\n## Restore a backup on the server\n"));
    }

    [Fact]
    public void BrokenLinks_AreFound()
    {
        var headings = HeadingsIn(File.ReadAllText(Path.Combine(Root, "docs", "offline.md")));

        Assert.DoesNotContain("no-such-heading", headings);
        Assert.False(File.Exists(Path.Combine(Root, "docs", "no-such-file.md")));
        Assert.Equal(["docs/no-such-file.md", "#x"], LinksIn("[a](docs/no-such-file.md) [b](https://example.com) [c](#x)\n```\n[d](ignored.md)\n```"));
    }

    private static List<string> LinksIn(string markdown)
    {
        var text = CodeBlock().Replace(markdown, "");
        return MarkdownLink().Matches(text).Select(m => m.Groups[1].Value)
            .Concat(ImageSource().Matches(text).Select(m => m.Groups[1].Value))
            .Where(link => !link.Contains("://") && !link.StartsWith("mailto:"))
            .ToList();
    }

    private static List<string> HeadingsIn(string markdown) =>
        Heading().Matches(CodeBlock().Replace(markdown, ""))
            .Select(m => NotInAnchor().Replace(m.Groups[1].Value.Trim().ToLowerInvariant(), "").Replace(' ', '-'))
            .ToList();

    private static string FindRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Farmsley.sln")))
        {
            folder = folder.Parent;
        }
        return folder?.FullName ?? throw new InvalidOperationException("Couldn't find the repository root.");
    }

    [GeneratedRegex(@"^```.*?^```", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    [GeneratedRegex(@"\]\(([^)\s]+)\)")]
    private static partial Regex MarkdownLink();

    [GeneratedRegex(@"<img[^>]*\ssrc=""([^""]+)""")]
    private static partial Regex ImageSource();

    [GeneratedRegex(@"^#{1,6}\s+(.+)$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex(@"[^\p{L}\p{N} _-]")]
    private static partial Regex NotInAnchor();
}
