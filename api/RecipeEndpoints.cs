using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
namespace Recipes.Api;

public static class RecipeEndpoints
{
    public static void MapRecipeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/recipes");

        group.MapGet("/", async (string? q, string? tag, RecipesDb db) =>
        {
            IQueryable<Recipe> query = db.Recipes.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = TextNormalizer.ForSearch(q);
                query = query.Where(r => r.SearchText.Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(tag))
            {
                var t = tag.Trim().ToLowerInvariant();   // same cleanup as stored tags
                query = query.Where(r => r.Tags.Contains(t));
            }

            var recipes = await query
             .OrderByDescending(r => r.UpdatedAt)
             .Select(r => new RecipeSummary(r.Id, r.Title, r.Tags, r.UpdatedAt))
             .ToListAsync();

            return TypedResults.Ok(recipes);
        });

        group.MapGet("/{id:int}", async Task<Results<Ok<RecipeResponse>, NotFound>> (int id, RecipesDb db) =>
        {
            var recipe = await db.Recipes.FindAsync(id);
            return recipe is null ? TypedResults.NotFound() : TypedResults.Ok(RecipeResponse.From(recipe));
        });

        group.MapPost("/", async Task<Created<RecipeResponse>> (RecipeInput input, RecipesDb db) =>
        {
            var now = DateTime.UtcNow;
            var newRecipe = new Recipe
            {
                Title = input.Title,
                Ingredients = input.Ingredients.ToList(),
                CreatedAt = now,
                UpdatedAt = now,
                Steps = CleanSteps(input.Steps),
                Tags = CleanTags(input.Tags),
            };
            newRecipe.RefreshSearchText();

            db.Recipes.Add(newRecipe);
            await db.SaveChangesAsync();

            return TypedResults.Created($"/api/recipes/{newRecipe.Id}", RecipeResponse.From(newRecipe));
        })
        .ProducesValidationProblem();

        group.MapPut("/{id:int}", async Task<Results<Ok<RecipeResponse>, NotFound>> (int id, RecipeInput input, RecipesDb db) =>
        {
            var recipe = await db.Recipes.FindAsync(id);
            if (recipe is null)
            {
                return TypedResults.NotFound();
            }

            recipe.Title = input.Title;
            recipe.Ingredients = input.Ingredients.ToList();
            recipe.UpdatedAt = DateTime.UtcNow;
            recipe.Steps = CleanSteps(input.Steps);
            recipe.Tags = CleanTags(input.Tags);
            recipe.RefreshSearchText();

            await db.SaveChangesAsync();

            return TypedResults.Ok(RecipeResponse.From(recipe));
        })
        .ProducesValidationProblem();

        group.MapDelete("/{id:int}", async Task<Results<NoContent, NotFound>> (int id, RecipesDb db) =>
        {
            var deleted = await db.Recipes.Where(r => r.Id == id).ExecuteDeleteAsync();   // returns how many rows were deleted

            if (deleted == 0)
            {
                return TypedResults.NotFound();
            }

            return TypedResults.NoContent();
        });

        group.MapGet("/tags", async (RecipesDb db) =>
        {
            var tagLists = await db.Recipes.Select(r => r.Tags).ToListAsync();   // runs SQL

            var tags = tagLists                                                  // in memory from here on
          .SelectMany(t => t)
          .GroupBy(t => t)
          .Select(g => new TagCount(g.Key, g.Count()))
          .OrderBy(x => x.Tag)
          .ToList();


            return TypedResults.Ok(tags);
        });

    }

    static List<string> CleanSteps(List<string>? strings)
    {
        if (strings is null)
        {
            return new List<string>();
        }

        return strings
            .Select(s => s.Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();
    }

    static List<string> CleanTags(List<string>? strings)
    {
        if (strings is null)
        {
            return new List<string>();
        }

        return strings
            .Select(s => s.Trim().ToLowerInvariant())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct()
            .ToList();
    }
}