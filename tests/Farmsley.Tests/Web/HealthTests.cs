using System.Net;
using Farmsley.Web.Services;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Farmsley.Tests.Web;

public class HealthTests(FarmsleyAppFactory app) : IClassFixture<FarmsleyAppFactory>
{
    [Fact]
    public async Task Health_AnswersHealthy_WithoutSigningIn()
    {
        var response = await app.CreateBrowser().GetAsync("/healthz");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task HealthRecordsPage_StillLivesAtSlashHealth()
    {
        var response = await app.CreateBrowser().GetAsync("/health");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login", response.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task DatabaseCheck_IsHealthy_OnAMigratedDatabase()
    {
        using var database = new TestDatabase();

        var result = await new DatabaseHealthCheck(database.Factory).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task DatabaseCheck_IsUnhealthy_WhenTheDatabaseIsEmpty()
    {
        // e.g. the connection string points at the wrong file, which SQLite would quietly create empty.
        using var database = new TestDatabase(migrate: false);

        var result = await new DatabaseHealthCheck(database.Factory).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }
}
