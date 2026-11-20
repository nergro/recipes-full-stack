using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Recipes.Api;

var builder = WebApplication.CreateBuilder(args);

var dataDir = Path.GetFullPath(builder.Configuration["DataDir"] ?? "data", builder.Environment.ContentRootPath);
var photosPath = Path.Combine(dataDir, "photos");
Directory.CreateDirectory(photosPath);
builder.Services.AddSingleton(new PhotoStorage(photosPath));

builder.Services.AddOpenApi();
builder.Services.AddDbContext<RecipesDb>(o => o.UseSqlite($"Data Source={Path.Combine(dataDir, "recipes.db")}"));
builder.Services.AddValidation();

builder.Services.AddProblemDetails();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler();
}
app.UseStatusCodePages();

app.Logger.LogInformation("Data directory: {DataDir}", dataDir);

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(photosPath),
    RequestPath = "/photos"
});

app.UseDefaultFiles();
app.UseStaticFiles();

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

app.Map("/api/{**rest}", () => TypedResults.NotFound());
app.MapFallbackToFile("index.html");

app.Run();
