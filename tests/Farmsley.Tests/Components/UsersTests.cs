using Bunit;
using Farmsley.Web.Components.Pages.Admin;
using Farmsley.Web.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Farmsley.Tests.Components;

public class UsersTests : ComponentTestBase
{
    private const string LockedEmail = "sam@farmsley.test";

    public UsersTests()
    {
        Services.AddLogging();
        Services.AddDataProtection();
        Services.AddScoped(_ => Database.CreateContext());
        Services.AddIdentityCore<ApplicationUser>(o => o.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders();
        SignInAsAdmin();

        var users = Services.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = LockedEmail, Email = LockedEmail, EmailConfirmed = true };
        Assert.True(users.CreateAsync(user, "Old-Passw0rd!").Result.Succeeded);
        users.AccessFailedAsync(user).Wait();
        users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(15)).Wait();
    }

    [Fact]
    public void LockedAccounts_AreBadged()
    {
        var row = Render<Users>().FindAll("tbody tr").Single(r => r.TextContent.Contains(LockedEmail));

        Assert.Equal("locked", row.QuerySelector(".badge.bg-danger")?.TextContent);
    }

    [Fact]
    public async Task ResettingThePassword_UnlocksTheAccount()
    {
        var cut = Render<Users>();
        var row = cut.FindAll("tbody tr").Single(r => r.TextContent.Contains(LockedEmail));

        row.QuerySelector("input")!.Change("New-Passw0rd!");
        cut.FindAll("tbody tr").Single(r => r.TextContent.Contains(LockedEmail)).QuerySelector("button.btn-outline-secondary")!.Click();

        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByEmailAsync(LockedEmail))!;
        Assert.False(await users.IsLockedOutAsync(user));
        Assert.Equal(0, await users.GetAccessFailedCountAsync(user));
        Assert.True(await users.CheckPasswordAsync(user, "New-Passw0rd!"));
        Assert.Null(cut.FindAll("tbody tr").Single(r => r.TextContent.Contains(LockedEmail)).QuerySelector(".badge.bg-danger"));
    }
}
