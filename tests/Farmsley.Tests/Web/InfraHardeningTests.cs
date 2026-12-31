namespace Farmsley.Tests.Web;

public class InfraHardeningTests
{
    private static readonly string Root = FindRoot();
    private static readonly string Bicep = File.ReadAllText(Path.Combine(Root, "infra", "main.bicep"));

    [Fact]
    public void StorageMasterKeys_AreSwitchedOff()
    {
        Assert.Contains("allowSharedKeyAccess: false", Bicep);
        Assert.Contains("allowBlobPublicAccess: false", Bicep);
    }

    [Theory]
    [InlineData("ftp")]
    [InlineData("scm")]
    public void WebAppPasswords_AreSwitchedOff(string kind)
    {
        var policy = Bicep.IndexOf($"name: '{kind}'", StringComparison.Ordinal);

        Assert.True(policy > 0, $"No basic publishing policy for {kind}");
        Assert.Contains("basicPublishingCredentialsPolicies", Bicep[..policy][^200..]);
        Assert.StartsWith("\n  properties: { allow: false }", Bicep[(policy + $"name: '{kind}'".Length)..].ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Docs_NeverUseTheStorageKey()
    {
        foreach (var document in Directory.GetFiles(Path.Combine(Root, "docs"), "*.md").Append(Path.Combine(Root, "README.md")))
        {
            Assert.DoesNotContain("--auth-mode key", File.ReadAllText(document));
            Assert.DoesNotContain("--account-key", File.ReadAllText(document));
        }
    }

    private static string FindRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Farmsley.sln")))
        {
            folder = folder.Parent;
        }
        return folder?.FullName ?? throw new InvalidOperationException("Couldn't find the repository root.");
    }
}
