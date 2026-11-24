using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Recipes.Api;

public class RecipesDb(DbContextOptions<RecipesDb> options) : DbContext(options)
{
    public DbSet<Recipe> Recipes { get; set; }
    public DbSet<MealPlan> MealPlans { get; set; }
    public DbSet<PlanEntry> PlanEntries { get; set; }
    public DbSet<PlanNote> PlanNotes { get; set; }

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<Recipe>().Property(r => r.SourceUrl).HasMaxLength(2000);

        builder.Entity<PlanEntry>(entry =>
        {
            entry.Property(e => e.Slot).HasConversion<string>().HasMaxLength(10);
            entry.Property(e => e.LeftoversSlot).HasConversion<string>().HasMaxLength(10);
            entry.Property(e => e.Title).HasMaxLength(200);

            // Deleting a plan deletes its entries.
            entry.HasOne(e => e.MealPlan)
                .WithMany(p => p.Entries)
                .HasForeignKey(e => e.MealPlanId)
                .OnDelete(DeleteBehavior.Cascade);

            // Deleting a recipe keeps the plan entry (with its saved Title), just unlinked.
            entry.HasOne(e => e.Recipe)
                .WithMany()
                .HasForeignKey(e => e.RecipeId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<PlanNote>(note =>
        {
            note.Property(n => n.Slot).HasConversion<string>().HasMaxLength(10);
            note.Property(n => n.Text).HasMaxLength(PlanNote.MaxLength);
            note.HasIndex(n => new { n.MealPlanId, n.DayIndex, n.Slot }).IsUnique(); // one note per slot
            note.HasOne(n => n.MealPlan)
                .WithMany(p => p.Notes)
                .HasForeignKey(n => n.MealPlanId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}

public class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    toDb => toDb,
    fromDb => DateTime.SpecifyKind(fromDb, DateTimeKind.Utc));
