using Bunit;
using Bunit.TestDoubles;
using Farmsley.Web.Data;
using Farmsley.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Farmsley.Tests.Components;

/// <summary>Renders real components against a migrated in-memory database, signed in as a member unless a test says otherwise.</summary>
public abstract class ComponentTestBase : BunitContext
{
    protected ComponentTestBase()
    {
        Services.AddSingleton(Database.Factory);
        Services.AddScoped<HerdService>();
        Services.AddScoped<DashboardItems>();
        Auth = AddAuthorization();
        Auth.SetAuthorized("member@farmsley.test");
    }

    protected TestDatabase Database { get; } = new();

    protected BunitAuthorizationContext Auth { get; }

    protected void SignInAsAdmin() => Auth.SetRoles(Roles.Admin);

    protected ApplicationDbContext Db() => Database.CreateContext();

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) Database.Dispose();
    }
}
