using Farmsley.Web.Domain;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Farmsley.Web.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Animal> Animals => Set<Animal>();
    public DbSet<Breed> Breeds => Set<Breed>();
    public DbSet<AnimalStatus> Statuses => Set<AnimalStatus>();
    public DbSet<DashboardItemSetting> DashboardItemSettings => Set<DashboardItemSetting>();
    public DbSet<Paddock> Paddocks => Set<Paddock>();
    public DbSet<Movement> Movements => Set<Movement>();
    public DbSet<HealthRecord> HealthRecords => Set<HealthRecord>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Store enums as readable strings rather than ints.
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Animal>(e =>
        {
            e.HasIndex(a => a.TagNumber).IsUnique();
            e.HasIndex(a => a.OfflineId).IsUnique();
            e.HasOne(a => a.Dam).WithMany().HasForeignKey(a => a.DamId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(a => a.Sire).WithMany().HasForeignKey(a => a.SireId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(a => a.CurrentPaddock).WithMany(p => p.Animals).HasForeignKey(a => a.CurrentPaddockId).OnDelete(DeleteBehavior.SetNull);
            // Breeds in use can't be deleted; the Settings page checks this first.
            e.HasOne(a => a.Breed).WithMany().HasForeignKey(a => a.BreedId).OnDelete(DeleteBehavior.Restrict);
            // Same for statuses: every animal needs one, and Settings only offers Delete for unused statuses.
            e.HasOne(a => a.Status).WithMany().HasForeignKey(a => a.StatusId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Breed>().HasIndex(b => b.Name).IsUnique();

        builder.Entity<AnimalStatus>().HasIndex(s => s.Name).IsUnique();

        builder.Entity<Paddock>().HasIndex(p => p.Name).IsUnique();

        builder.Entity<Movement>(e =>
        {
            e.HasOne(m => m.Animal).WithMany(a => a.Movements).HasForeignKey(m => m.AnimalId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(m => m.FromPaddock).WithMany().HasForeignKey(m => m.FromPaddockId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(m => m.ToPaddock).WithMany().HasForeignKey(m => m.ToPaddockId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(m => m.OfflineId).IsUnique();
        });

        builder.Entity<HealthRecord>(e =>
        {
            e.HasOne(h => h.Animal).WithMany(a => a.HealthRecords).HasForeignKey(h => h.AnimalId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(h => h.OfflineId).IsUnique();
        });
    }
}
