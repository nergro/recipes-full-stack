using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Recipes.Api.Tests;

public class RecipesApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Username = "tester";
    public const string Password = "correct horse battery staple";

    public string DataDir { get; } =
        Path.Combine(Path.GetTempPath(), "recipes-tests", Guid.NewGuid().ToString("N"));

    // Logged in once per factory, shared by the tests in a class (keeps under the login rate limit).
    public HttpClient Client { get; private set; } = null!;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("DataDir", DataDir);
        builder.UseSetting("Auth:Username", Username);
        builder.UseSetting("Auth:PasswordHash", new PasswordHasher<string>().HashPassword("", Password));
    }

    public async Task InitializeAsync()
    {
        Client = CreateClient();
        await Client.LoginAsync();
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (Directory.Exists(DataDir))
        {
            Directory.Delete(DataDir, recursive: true);
        }
    }
}
