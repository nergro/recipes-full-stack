using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Recipes.Api.Tests;

// Extension methods on HttpClient, so tests can write `await _client.CreateRecipeAsync(...)`.
// Same idea as MapRecipeEndpoints(this IEndpointRouteBuilder app) in the API.
public static class TestHelpers
{
    public static async Task<HttpResponseMessage> LoginAsync(
        this HttpClient client,
        string username = RecipesApiFactory.Username,
        string password = RecipesApiFactory.Password,
        bool ensureSuccess = true)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username, password });
        if (ensureSuccess)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        return response;
    }

    public static async Task<RecipeResponse> CreateRecipeAsync(
        this HttpClient client,
        string title,
        string[]? ingredients = null,
        string[]? steps = null,
        string[]? tags = null,
        int? servings = null)
    {
        var response = await client.PostAsJsonAsync("/api/recipes", new
        {
            title,
            ingredients = ingredients ?? ["Flour"],
            steps,
            tags,
            servings,
        });

        // Fail loudly here if setup goes wrong, instead of a confusing null error later.
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var recipe = await response.Content.ReadFromJsonAsync<RecipeResponse>();
        Assert.NotNull(recipe);
        return recipe;
    }

    public static async Task<PlanResponse> CreatePlanAsync(this HttpClient client, DateOnly startDate, int days = 7)
    {
        var response = await client.PostAsJsonAsync("/api/plans", new { startDate, days });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var plan = await response.Content.ReadFromJsonAsync<PlanResponse>();
        Assert.NotNull(plan);
        return plan;
    }

    // entry is an anonymous object, e.g. new { dayIndex = 0, slot = "Dinner", title = "Šaltekai", portions = 4 }
    public static async Task<PlanEntryResponse> AddEntryAsync(this HttpClient client, int planId, object entry)
    {
        var response = await client.PostAsJsonAsync($"/api/plans/{planId}/entries", entry);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<PlanEntryResponse>();
        Assert.NotNull(created);
        return created;
    }

    public static Task<HttpResponseMessage> UploadPhotoAsync(
        this HttpClient client,
        int recipeId,
        string contentType = "image/jpeg",
        byte[]? bytes = null)
    {
        var file = new ByteArrayContent(bytes ?? [0xFF, 0xD8, 0xFF, 0xE0]);   // a few fake JPEG bytes
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);

        var content = new MultipartFormDataContent();
        content.Add(file, "file", "photo.jpg");   // "file" must match the IFormFile parameter name

        return client.PostAsync($"/api/recipes/{recipeId}/photo", content);
    }
}
