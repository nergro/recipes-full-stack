using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Recipes.Api;

public class RecipesDb(DbContextOptions<RecipesDb> options) : DbContext(options)
{
    public DbSet<Recipe> Recipes { get; set; }

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }
}

public class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    toDb => toDb,
    fromDb => DateTime.SpecifyKind(fromDb, DateTimeKind.Utc));