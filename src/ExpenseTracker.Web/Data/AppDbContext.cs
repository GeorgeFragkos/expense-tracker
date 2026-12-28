using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ExpenseTracker.Web.Data;

/// <summary>The app's database, including the owner's sign-in details.</summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityUserContext<IdentityUser>(options)
{
    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<RecurringPayment> RecurringPayments => Set<RecurringPayment>();

    public DbSet<DuplicateDismissal> DuplicateDismissals => Set<DuplicateDismissal>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<MerchantRule> MerchantRules => Set<MerchantRule>();

    public DbSet<CaptureKey> CaptureKeys => Set<CaptureKey>();

    public DbSet<AppSettings> Settings => Set<AppSettings>();

    /// <inheritdoc />
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcConverter>();
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Payment>(payment =>
        {
            payment.Property(p => p.Source).HasConversion<string>();
            payment.HasIndex(p => p.Date);
            payment.HasIndex(p => p.CaptureFingerprint).IsUnique();

            // No foreign key: repeating payments are never removed, and adding one would rebuild the whole table.
            payment.HasIndex(p => new { p.RecurringPaymentId, p.RecurringDueDate }).IsUnique();

            // Payments must be moved to another category first, never deleted with it.
            payment.HasOne<Category>().WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DuplicateDismissal>(dismissal =>
        {
            dismissal.HasKey(d => new { d.FirstId, d.SecondId });
            dismissal.HasOne<Payment>().WithMany().HasForeignKey(d => d.FirstId).OnDelete(DeleteBehavior.Cascade);
            dismissal.HasOne<Payment>().WithMany().HasForeignKey(d => d.SecondId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RecurringPayment>(recurring =>
        {
            recurring.Property(r => r.Frequency).HasConversion<string>();
            recurring.HasOne<Category>().WithMany().HasForeignKey(r => r.CategoryId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Category>(category =>
        {
            category.Property(c => c.Name).UseCollation("NOCASE");
            category.HasIndex(c => c.Name).IsUnique();
            category.HasData(
                new Category { Id = 1, Name = "Groceries" },
                new Category { Id = 2, Name = "Eating out" },
                new Category { Id = 3, Name = "Transport" },
                new Category { Id = 4, Name = "Home" },
                new Category { Id = 5, Name = "Bills" },
                new Category { Id = 6, Name = "Health" },
                new Category { Id = 7, Name = "Shopping" },
                new Category { Id = 8, Name = "Fun" },
                new Category { Id = 9, Name = "Other", IsFallback = true });
        });

        modelBuilder.Entity<MerchantRule>(rule =>
        {
            rule.HasKey(r => r.MerchantKey);

            // Without its category a shop has nothing to remember, so it uses the fallback again.
            rule.HasOne<Category>().WithMany().HasForeignKey(r => r.CategoryId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AppSettings>().HasData(new AppSettings { TimeZoneId = "UTC" });
    }

    /// <summary>SQLite does not remember that a time is UTC, so mark it again when reading.</summary>
    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        value => value,
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
