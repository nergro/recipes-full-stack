using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Recipes.Api;

if (args is ["hash-password"])
{
    Console.Write("Password: ");
    var password = Console.ReadLine() ?? "";
    Console.WriteLine(new PasswordHasher<string>().HashPassword("", password));
    return;
}

var builder = WebApplication.CreateBuilder(args);

var dataDir = Path.GetFullPath(builder.Configuration["DataDir"] ?? "data", builder.Environment.ContentRootPath);
var photosPath = Path.Combine(dataDir, "photos");
Directory.CreateDirectory(photosPath);
builder.Services.AddSingleton(new PhotoStorage(photosPath));
builder.Services.AddHttpClient<WebFetcher>(WebFetcher.Configure)
    .ConfigurePrimaryHttpMessageHandler(WebFetcher.CreateHandler);

builder.Services.AddMemoryCache();
builder.Services.AddScoped<RecipeIdeas>();
builder.Services.AddOpenApi();
builder.Services.AddDbContext<RecipesDb>(o => o.UseSqlite($"Data Source={Path.Combine(dataDir, "recipes.db")}"));
builder.Services.AddValidation();

builder.Services.AddProblemDetails();

builder.Services.AddOptions<AuthOptions>()
    .Bind(builder.Configuration.GetSection("Auth"))
    .Validate(o => o.Username != "" && o.PasswordHash != "", "Auth:Username and Auth:PasswordHash must be set.")
    .ValidateOnStart();

builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDir, "keys")));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "recipes.auth";
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        o.ExpireTimeSpan = TimeSpan.FromDays(30);
        o.SlidingExpiration = true;
        o.Events.OnRedirectToLogin = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        o.Events.OnRedirectToAccessDenied = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddFixedWindowLimiter("login", limiter =>
    {
        limiter.PermitLimit = 5;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler();
}
app.UseStatusCodePages();

app.Logger.LogInformation("Data directory: {DataDir}", dataDir);

app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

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
    app.MapOpenApi().AllowAnonymous();
}

app.MapGet("/api/health", () => TypedResults.Ok(new { status = "ok" })).AllowAnonymous();

app.MapAuthEndpoints();
app.MapRecipeEndpoints();
app.MapPlanEndpoints();

var contentTypes = new FileExtensionContentTypeProvider();
app.MapGet("/photos/{fileName}", Results<PhysicalFileHttpResult, NotFound> (string fileName) =>
{
    var path = Path.Combine(photosPath, Path.GetFileName(fileName));
    if (!File.Exists(path) || !contentTypes.TryGetContentType(path, out var contentType))
    {
        return TypedResults.NotFound();
    }
    return TypedResults.PhysicalFile(path, contentType);
});

app.Map("/api/{**rest}", () => TypedResults.NotFound());
app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();
