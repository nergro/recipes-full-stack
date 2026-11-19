using Microsoft.EntityFrameworkCore;
using Recipes.Api;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddDbContext<RecipesDb>(o => o.UseSqlite("Data Source=recipes.db"));
builder.Services.AddValidation();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<RecipesDb>();
    db.Database.Migrate();

    var missing = db.Recipes.Where(r => r.SearchText == "").ToList();
    foreach (var recipe in missing)
    {
        recipe.RefreshSearchText();
    }
    db.SaveChanges();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGet("/api/health", () =>
{
    return TypedResults.Ok(new { status = "ok" });
});

app.MapRecipeEndpoints();

app.Run();
