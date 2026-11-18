using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Recipes.Api;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddDbContext<RecipesDb>(o => o.UseSqlite("Data Source=recipes.db"));


var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<RecipesDb>().Database.Migrate();
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGet("/api/health", () =>
{
    return TypedResults.Ok(new { status = "ok" });
});

app.MapGet("/api/recipes", async (RecipesDb db) =>
{
    var recipes = await db.Recipes.ToListAsync();
    return TypedResults.Ok(recipes);
});

app.MapGet("/api/recipes/{id:int}", async Task<Results<Ok<Recipe>, NotFound>> (int id, RecipesDb db) =>
{
    var recipe = await db.Recipes.FindAsync(id);
    return recipe is null ? TypedResults.NotFound() : TypedResults.Ok(recipe);
});

app.MapPost("/api/recipes", async (CreateRecipe input, RecipesDb db) =>
{
    var newRecipe = new Recipe
    {
        Title = input.Title,
        Ingredients = input.Ingredients.ToList()
    };

    db.Recipes.Add(newRecipe);
    await db.SaveChangesAsync();

    return TypedResults.Created($"/api/recipes/{newRecipe.Id}", newRecipe);
});

app.Run();



