using Farmsley.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Farmsley.Tests;

/// <summary>
/// An in-memory SQLite database built by running the real migrations, so tests exercise the same schema as the app.
/// The connection stays open for the lifetime of the object; closing it discards the database.
/// </summary>
public sealed class TestDatabase : IDisposable
{
    // IdentityDbContext builds its tables from IdentityOptions, so this must match the schema version set in Program.cs.
    private static readonly IServiceProvider IdentityServices = new ServiceCollection()
        .Configure<IdentityOptions>(o => o.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
        .BuildServiceProvider();

    private readonly SqliteConnection connection = new("DataSource=:memory:");

    public TestDatabase(bool migrate = true)
    {
        connection.Open();
        Options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .UseApplicationServiceProvider(IdentityServices)
            .Options;
        if (migrate)
        {
            using var db = CreateContext();
            db.Database.Migrate();
        }
    }

    public DbContextOptions<ApplicationDbContext> Options { get; }

    public SqliteConnection Connection => connection;

    public ApplicationDbContext CreateContext() => new(Options);

    public IDbContextFactory<ApplicationDbContext> Factory => new ContextFactory(this);

    /// <summary>The id of a status by name, e.g. one of the Active/Sold/Dead/Culled statuses the migrations start with.</summary>
    public int StatusId(string name)
    {
        using var db = CreateContext();
        return db.Statuses.Single(s => s.Name == name).Id;
    }

    public void Dispose() => connection.Dispose();

    private sealed class ContextFactory(TestDatabase database) : IDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext() => database.CreateContext();
    }
}
