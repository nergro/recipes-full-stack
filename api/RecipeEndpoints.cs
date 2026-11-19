using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
namespace Recipes.Api;

public static class RecipeEndpoints
{
    public static void MapRecipeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/recipes");

        group.MapGet("/", async (RecipesDb db) =>
        {
            var recipes = await db.Recipes.ToListAsync();
            return TypedResults.Ok(recipes.Select(RecipeResponse.From));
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
                UpdatedAt = now
            };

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

    }
}