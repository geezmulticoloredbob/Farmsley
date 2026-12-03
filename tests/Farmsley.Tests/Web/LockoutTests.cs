using System.Net;

namespace Farmsley.Tests.Web;

/// <summary>Repeated wrong passwords lock an account. Each test gets its own app, so lockouts don't leak between tests.</summary>
public class LockoutTests : IAsyncLifetime
{
    private readonly FarmsleyAppFactory app = new();

    [Fact]
    public async Task FiveWrongPasswords_LockTheAccount_EvenForTheRightPassword()
    {
        for (var i = 0; i < 5; i++)
        {
            await app.LogInAsync(FarmsleyAppFactory.MemberEmail, "Wrong-Passw0rd!");
        }

        var (_, response) = await app.LogInAsync(FarmsleyAppFactory.MemberEmail, FarmsleyAppFactory.Password);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Account/Lockout", response.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task FourWrongPasswords_StillLetTheRightOneIn()
    {
        for (var i = 0; i < 4; i++)
        {
            await app.LogInAsync(FarmsleyAppFactory.MemberEmail, "Wrong-Passw0rd!");
        }

        var member = await app.LogInAsAsync(FarmsleyAppFactory.MemberEmail);

        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/animals")).StatusCode);
    }

    [Fact]
    public async Task LockingOneAccount_DoesNotAffectOthers()
    {
        for (var i = 0; i < 5; i++)
        {
            await app.LogInAsync(FarmsleyAppFactory.MemberEmail, "Wrong-Passw0rd!");
        }

        await app.LogInAsAsync(FarmsleyAppFactory.AdminEmail);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await app.DisposeAsync();
}
