using Microsoft.AspNetCore.Http.HttpResults;
using Recipes.Api;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddSingleton<RecipeStore>();

var app = builder.Build();


// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGet("/api/health", () =>
{
    return TypedResults.Ok(new { status = "ok" });
});

app.MapGet("/api/recipes", (RecipeStore store) =>
{
    var recipes = store.GetAll();
    return TypedResults.Ok(recipes);
});

app.MapGet("/api/recipes/{id:int}", Results<Ok<Recipe>, NotFound> (int id, RecipeStore store) =>
{
    var recipe = store.GetById(id);
    return recipe is null ? TypedResults.NotFound() : TypedResults.Ok(recipe);
});

app.MapPost("/api/recipes", (CreateRecipe input, RecipeStore store) =>
{
    var recipe = store.Add(input);
    return TypedResults.Created($"/api/recipes/{recipe.Id}", recipe);
});

app.Run();



