using Microsoft.AspNetCore.Http.HttpResults;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

var recipes = new List<Recipe>
{
    new Recipe(1, "Spaghetti Bolognese", new[] { "spaghetti", "ground beef", "tomato sauce", "onion", "garlic" }),
    new Recipe(2, "Chicken Curry", new[] { "chicken", "curry powder", "coconut milk", "onion", "garlic" }),
    new Recipe(3, "Vegetable Stir-Fry", new[] { "broccoli", "carrots", "bell peppers", "soy sauce", "ginger" })
};
var nextId = 4;

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGet("/api/health", () =>
{
    return TypedResults.Ok(new { status = "ok" });
});

app.MapGet("/api/recipes", () =>
{
    return TypedResults.Ok(recipes);
});

app.MapGet("/api/recipes/{id:int}", Results<Ok<Recipe>, NotFound> (int id) =>
{
    var recipe = recipes.FirstOrDefault(r => r.Id == id);
    if (recipe == null)
    {
        return TypedResults.NotFound();
    }
    return TypedResults.Ok(recipe);
});

app.MapPost("/api/recipes", (CreateRecipe input) =>
{
    var id = nextId++;
    var recipe = new Recipe(id, input.Title, input.Ingredients);
    recipes.Add(recipe);

    return TypedResults.Created($"/api/recipes/{recipe.Id}", recipe);
});

app.Run();



public record Recipe(int Id, string Title, string[] Ingredients);

public record CreateRecipe(string Title, string[] Ingredients);