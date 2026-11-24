using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Recipes.Api.Tests;

/// <summary>Stands in for the internet: answers only the URLs a test registers.</summary>
public class FakeWeb : HttpMessageHandler
{
    private readonly Dictionary<string, (HttpStatusCode Status, string ContentType, byte[] Body)> _pages = new();

    public void Add(string url, string contentType, byte[] body, HttpStatusCode status = HttpStatusCode.OK) =>
        _pages[url] = (status, contentType, body);

    public void AddHtml(string url, string html) => Add(url, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(html));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var response = _pages.TryGetValue(request.RequestUri!.ToString(), out var page)
            ? new HttpResponseMessage(page.Status) { Content = new ByteArrayContent(page.Body) }
            : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("") };
        if (_pages.ContainsKey(request.RequestUri!.ToString()))
        {
            response.Content.Headers.TryAddWithoutValidation("Content-Type", page.ContentType);
        }
        response.RequestMessage = request;
        return Task.FromResult(response);
    }
}

/// <summary>The normal test API, but WebFetcher talks to <see cref="FakeWeb"/> instead of the network.</summary>
public class ImportApiFactory : RecipesApiFactory
{
    public FakeWeb Web { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.AddHttpClient<WebFetcher>().ConfigurePrimaryHttpMessageHandler(() => Web));
    }
}

public class ImportEndpointsTests(ImportApiFactory factory) : IClassFixture<ImportApiFactory>
{
    private readonly HttpClient _client = factory.Client;

    private const string RecipePage = """
        <html><head><script type="application/ld+json">
        { "@type": "Recipe", "name": "Tradicinis kiaulienos guliašas", "recipeYield": "6",
          "image": "https://img.example.lt/33252.jpg",
          "recipeCategory": "raudona mėsa",
          "recipeIngredient": ["500 gramų kiaulienos kumpio", "1 vienetas morkų"],
          "recipeInstructions": "1. Supjaustykite.2. Troškinkite 30 min.3. Patiekite." }
        </script></head><body></body></html>
        """;

    // Smallest valid-looking JPEG header; the API only checks the content type and size.
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10];

    [Fact]
    public async Task Import_returns_a_draft_without_saving_anything()
    {
        factory.Web.AddHtml("https://recipes.example.lt/guliasas", RecipePage);
        var before = await _client.GetFromJsonAsync<List<RecipeSummary>>("/api/recipes");

        var response = await _client.PostAsJsonAsync("/api/recipes/import", new { url = "https://recipes.example.lt/guliasas" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var draft = await response.Content.ReadFromJsonAsync<RecipeDraft>();
        Assert.NotNull(draft);
        Assert.Equal("Tradicinis kiaulienos guliašas", draft.Title);
        Assert.Equal(["500 gramų kiaulienos kumpio", "1 vienetas morkų"], draft.Ingredients);
        Assert.Equal(["Supjaustykite.", "Troškinkite 30 min.", "Patiekite."], draft.Steps);
        Assert.Equal(6, draft.Servings);
        Assert.Equal(["raudona mėsa"], draft.SuggestedTags);
        Assert.Equal("https://img.example.lt/33252.jpg", draft.ImageUrl);
        Assert.Equal("https://recipes.example.lt/guliasas", draft.SourceUrl);

        var after = await _client.GetFromJsonAsync<List<RecipeSummary>>("/api/recipes");
        Assert.Equal(before!.Count, after!.Count);
    }

    [Fact]
    public async Task Page_without_recipe_data_returns_422()
    {
        factory.Web.AddHtml("https://blog.example.lt/post", "<html><body><h1>Mano guliašas</h1></body></html>");

        var response = await _client.PostAsJsonAsync("/api/recipes/import", new { url = "https://blog.example.lt/post" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("No recipe found on that page", problem!.Title);
    }

    [Fact]
    public async Task Page_that_fails_to_load_returns_502_with_a_readable_message()
    {
        var response = await _client.PostAsJsonAsync("/api/recipes/import", new { url = "https://gone.example.lt/missing" });

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Contains("gone.example.lt", problem!.Detail);
    }

    [Theory]
    [InlineData("lamaistas.lt/receptas/x")]
    [InlineData("javascript:alert(1)")]
    [InlineData("http://localhost:8080/api/recipes")]
    [InlineData("")]
    public async Task Import_rejects_anything_but_a_web_link(string url)
    {
        var response = await _client.PostAsJsonAsync("/api/recipes/import", new { url });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Contains("Url", problem!.Errors.Keys);
    }

    [Fact]
    public async Task Photo_from_url_downloads_and_serves_the_image()
    {
        factory.Web.Add("https://img.example.lt/photo.jpg", "image/jpeg", Jpeg);
        var recipe = await _client.CreateRecipeAsync("Su nuotrauka");

        var response = await _client.PostAsJsonAsync($"/api/recipes/{recipe.Id}/photo-from-url", new { url = "https://img.example.lt/photo.jpg" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<RecipeResponse>();
        var image = await _client.GetAsync(updated!.PhotoUrl);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal(Jpeg, await image.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Photo_from_url_refuses_files_that_are_not_images()
    {
        factory.Web.AddHtml("https://img.example.lt/not-an-image", "<html></html>");
        var recipe = await _client.CreateRecipeAsync("Be nuotraukos");

        var response = await _client.PostAsJsonAsync($"/api/recipes/{recipe.Id}/photo-from-url", new { url = "https://img.example.lt/not-an-image" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var reloaded = await _client.GetFromJsonAsync<RecipeResponse>($"/api/recipes/{recipe.Id}");
        Assert.Null(reloaded!.PhotoUrl);
    }

    [Fact]
    public async Task Photo_from_url_for_a_missing_recipe_returns_404()
    {
        var response = await _client.PostAsJsonAsync("/api/recipes/999999/photo-from-url", new { url = "https://img.example.lt/photo.jpg" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Source_url_is_saved_trimmed_and_can_be_cleared()
    {
        var created = await _client.PostAsJsonAsync("/api/recipes", new
        {
            title = "Guliašas", ingredients = new[] { "Kiauliena" }, sourceUrl = "  https://www.lamaistas.lt/receptas/x-1 ",
        });
        var recipe = await created.Content.ReadFromJsonAsync<RecipeResponse>();
        Assert.Equal("https://www.lamaistas.lt/receptas/x-1", recipe!.SourceUrl);

        await _client.PutAsJsonAsync($"/api/recipes/{recipe.Id}", new { title = "Guliašas", ingredients = new[] { "Kiauliena" }, sourceUrl = "" });

        var reloaded = await _client.GetFromJsonAsync<RecipeResponse>($"/api/recipes/{recipe.Id}");
        Assert.Null(reloaded!.SourceUrl);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("lamaistas.lt")]
    public async Task Source_url_must_be_a_web_link(string sourceUrl)
    {
        var response = await _client.PostAsJsonAsync("/api/recipes", new { title = "x", ingredients = new[] { "y" }, sourceUrl });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Contains("SourceUrl", problem!.Errors.Keys);
    }
}
