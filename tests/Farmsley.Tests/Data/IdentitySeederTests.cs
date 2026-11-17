using Farmsley.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Farmsley.Tests.Data;

public class IdentitySeederTests : IDisposable
{
    private const string AdminEmail = "admin@farmsley.test";
    private const string MemberEmail = "member@farmsley.test";
    private const string Password = "Seed-Passw0rd!";

    private readonly TestDatabase database = new();
    private readonly ServiceProvider services;

    public IdentitySeederTests()
    {
        var collection = new ServiceCollection();
        collection.AddLogging();
        collection.AddScoped(_ => database.CreateContext());
        collection.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();
        services = collection.BuildServiceProvider();
    }

    public void Dispose()
    {
        services.Dispose();
        database.Dispose();
    }

    [Fact]
    public async Task SeedAsync_CreatesConfiguredUsersWithConfirmedEmailsAndRoles()
    {
        await SeedAsync(Users((AdminEmail, Password, true), (MemberEmail, Password, false)));

        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await users.FindByEmailAsync(AdminEmail);
        var member = await users.FindByEmailAsync(MemberEmail);
        Assert.NotNull(admin);
        Assert.NotNull(member);
        Assert.True(admin.EmailConfirmed);
        Assert.True(await users.IsInRoleAsync(admin, Roles.Admin));
        Assert.False(await users.IsInRoleAsync(member, Roles.Admin));
        Assert.True(await users.CheckPasswordAsync(member, Password));
    }

    [Fact]
    public async Task SeedAsync_LeavesExistingAccountsAlone()
    {
        await SeedAsync(Users((MemberEmail, Password, false)));
        await SeedAsync(Users((MemberEmail, "Different-Passw0rd!", true)));

        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var member = await users.FindByEmailAsync(MemberEmail);
        Assert.Single(users.Users);
        Assert.True(await users.CheckPasswordAsync(member!, Password));
        Assert.False(await users.IsInRoleAsync(member!, Roles.Admin));
    }

    [Fact]
    public async Task SeedAsync_SkipsUsersWithInvalidPasswords()
    {
        await SeedAsync(Users((MemberEmail, "short", false), (AdminEmail, Password, true)));

        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await users.FindByEmailAsync(MemberEmail));
        Assert.NotNull(await users.FindByEmailAsync(AdminEmail));
    }

    private async Task SeedAsync(IConfiguration config)
    {
        using var scope = services.CreateScope();
        await IdentitySeeder.SeedAsync(scope.ServiceProvider, config);
    }

    private static IConfiguration Users(params (string Email, string Password, bool Admin)[] users)
    {
        var values = new Dictionary<string, string?>();
        for (var i = 0; i < users.Length; i++)
        {
            values[$"Seed:Users:{i}:Email"] = users[i].Email;
            values[$"Seed:Users:{i}:Password"] = users[i].Password;
            values[$"Seed:Users:{i}:Admin"] = users[i].Admin.ToString();
        }
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
