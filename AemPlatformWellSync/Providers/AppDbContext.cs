using AemPlatformWellSync.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace AemPlatformWellSync.Providers;
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<Platform> Platforms => Set<Platform>();
    public DbSet<Well> Wells => Set<Well>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Platform>(platform =>
        {
            platform.ToTable("Platform");
            // IDs come from the API, so these are not identity columns
            platform.Property(p => p.Id).ValueGeneratedNever();
            platform.Property(p => p.UniqueName).HasMaxLength(256);
        });

        modelBuilder.Entity<Well>(well =>
        {
            well.ToTable("Well");
            well.Property(w => w.Id).ValueGeneratedNever();
            well.Property(w => w.UniqueName).HasMaxLength(256);
            well.HasOne(w => w.Platform)
                .WithMany(p => p.Wells)
                .HasForeignKey(w => w.PlatformId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
