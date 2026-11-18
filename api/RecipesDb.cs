using Microsoft.EntityFrameworkCore;

namespace Recipes.Api;

public class RecipesDb(DbContextOptions<RecipesDb> options) : DbContext(options)
{
    public DbSet<Recipe> Recipes { get; set; }
}