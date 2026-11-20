using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Recipes.Api;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddDbContext<RecipesDb>(o => o.UseSqlite("Data Source=recipes.db"));
builder.Services.AddValidation();

var photosPath = Path.Combine(builder.Environment.ContentRootPath, "photos");
Directory.CreateDirectory(photosPath);
builder.Services.AddSingleton(new PhotoStorage(photosPath));

var app = builder.Build();

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(photosPath),
    RequestPath = "/photos"
});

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
