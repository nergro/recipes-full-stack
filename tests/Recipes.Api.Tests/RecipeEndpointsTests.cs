using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;

namespace Recipes.Api.Tests;

public class RecipeEndpointsTests(RecipesApiFactory factory) : IClassFixture<RecipesApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Health_returns_ok()
    {
        var response = await _client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Create_then_get_returns_the_recipe()
    {
        // Arrange
        var created = await _client.CreateRecipeAsync("Cepelinai", ingredients: ["Bulvės", "Mėsa"]);

        // Act
        var response = await _client.GetAsync($"/api/recipes/{created.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var recipe = await response.Content.ReadFromJsonAsync<RecipeResponse>();
        Assert.NotNull(recipe);
        Assert.Equal("Cepelinai", recipe.Title);
        Assert.Equal(["Bulvės", "Mėsa"], recipe.Ingredients);
        Assert.Equal(recipe.CreatedAt, recipe.UpdatedAt);
        Assert.Equal(DateTimeKind.Utc, recipe.CreatedAt.Kind);
    }

    [Fact]
    public async Task Create_returns_location_of_the_new_recipe()
    {
        var response = await _client.PostAsJsonAsync("/api/recipes", new { title = "Blynai", ingredients = new[] { "Miltai" } });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var recipe = await response.Content.ReadFromJsonAsync<RecipeResponse>();
        Assert.Equal($"/api/recipes/{recipe!.Id}", response.Headers.Location?.ToString());
    }

    [Theory]
    [InlineData("""{ "ingredients": ["Flour"] }""", "Title")]
    [InlineData("""{ "title": "No ingredients" }""", "Ingredients")]
    [InlineData("""{ "title": "Empty ingredients", "ingredients": [] }""", "Ingredients")]
    [InlineData("""{ "title": "Zero servings", "ingredients": ["x"], "servings": 0 }""", "Servings")]
    [InlineData("""{ "title": "Too many servings", "ingredients": ["x"], "servings": 101 }""", "Servings")]
    public async Task Invalid_recipe_returns_400_with_the_field_name(string json, string expectedErrorField)
    {
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        var response = await _client.PostAsync("/api/recipes", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Contains(expectedErrorField, problem!.Errors.Keys);
    }

    [Fact]
    public async Task Get_missing_recipe_returns_404()
    {
        var response = await _client.GetAsync("/api/recipes/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Put_missing_recipe_returns_404()
    {
        var response = await _client.PutAsJsonAsync("/api/recipes/999999", new { title = "Nothing", ingredients = new[] { "x" } });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Delete_missing_recipe_returns_404()
    {
        var response = await _client.DeleteAsync("/api/recipes/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Put_replaces_fields_and_bumps_updatedAt()
    {
        var created = await _client.CreateRecipeAsync("Old title", tags: ["soup"], servings: 4);

        var response = await _client.PutAsJsonAsync($"/api/recipes/{created.Id}", new { title = "New title", ingredients = new[] { "Water" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<RecipeResponse>();
        Assert.Equal("New title", updated!.Title);
        Assert.Empty(updated.Tags);                        // PUT replaces everything: tags were omitted
        Assert.Null(updated.Servings);                     // ...and so were servings
        Assert.Equal(created.CreatedAt, updated.CreatedAt);
        Assert.True(updated.UpdatedAt > created.UpdatedAt);
    }

    [Fact]
    public async Task Servings_are_saved_and_returned()
    {
        var created = await _client.CreateRecipeAsync("Serves four", servings: 4);

        var recipe = await _client.GetFromJsonAsync<RecipeResponse>($"/api/recipes/{created.Id}");

        Assert.Equal(4, created.Servings);
        Assert.Equal(4, recipe!.Servings);
    }

    [Fact]
    public async Task List_includes_servings()
    {
        var created = await _client.CreateRecipeAsync("Listed with servings", servings: 6);

        var list = await _client.GetFromJsonAsync<List<RecipeSummary>>("/api/recipes");

        var summary = Assert.Single(list!, r => r.Id == created.Id);
        Assert.Equal(6, summary.Servings);
    }

    [Fact]
    public async Task Servings_are_optional()
    {
        var recipe = await _client.CreateRecipeAsync("No servings given");

        Assert.Null(recipe.Servings);
    }

    [Fact]
    public async Task Tags_are_trimmed_lowercased_and_deduplicated()
    {
        var recipe = await _client.CreateRecipeAsync("Messy tags", tags: ["Soup", " soup", "SOUP ", "", "  "]);

        Assert.Equal(["soup"], recipe.Tags);
    }

    [Fact]
    public async Task Repeated_steps_are_kept_but_empty_ones_dropped()
    {
        var recipe = await _client.CreateRecipeAsync("Stirring", steps: ["Stir.", " Wait ", "", "Stir."]);

        Assert.Equal(["Stir.", "Wait", "Stir."], recipe.Steps);
    }

    [Theory]
    [InlineData("saltibarsciai")]   // no accents
    [InlineData("ŠALTI")]           // uppercase, with accents
    [InlineData("burokeliai")]      // matches an ingredient, not the title
    public async Task Search_ignores_accents_and_case(string query)
    {
        var created = await _client.CreateRecipeAsync("Šaltibarščiai", ingredients: ["Burokėliai", "Kefyras"]);

        var results = await _client.GetFromJsonAsync<List<RecipeSummary>>($"/api/recipes?q={Uri.EscapeDataString(query)}");

        Assert.Contains(results!, r => r.Id == created.Id);
    }

    [Fact]
    public async Task Search_without_a_match_does_not_return_the_recipe()
    {
        var created = await _client.CreateRecipeAsync("Kugelis");

        var results = await _client.GetFromJsonAsync<List<RecipeSummary>>("/api/recipes?q=pica");

        Assert.DoesNotContain(results!, r => r.Id == created.Id);
    }

    [Fact]
    public async Task Tag_filter_is_case_insensitive()
    {
        var tagged = await _client.CreateRecipeAsync("Tagged", tags: ["Desertas"]);
        var untagged = await _client.CreateRecipeAsync("Untagged");

        var results = await _client.GetFromJsonAsync<List<RecipeSummary>>("/api/recipes?tag=DESERTAS");

        Assert.Contains(results!, r => r.Id == tagged.Id);
        Assert.DoesNotContain(results!, r => r.Id == untagged.Id);
    }

    [Fact]
    public async Task Tags_endpoint_counts_recipes_per_tag()
    {
        // A tag name no other test uses, so other tests' recipes can't change the count.
        await _client.CreateRecipeAsync("Count 1", tags: ["counted-tag"]);
        await _client.CreateRecipeAsync("Count 2", tags: ["Counted-Tag"]);

        var tags = await _client.GetFromJsonAsync<List<TagCount>>("/api/recipes/tags");

        Assert.Contains(new TagCount("counted-tag", 2), tags!);
    }

    [Fact]
    public async Task Delete_then_get_returns_404()
    {
        var created = await _client.CreateRecipeAsync("To delete");

        var delete = await _client.DeleteAsync($"/api/recipes/{created.Id}");
        var get = await _client.GetAsync($"/api/recipes/{created.Id}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
    }

    [Fact]
    public async Task Unknown_api_route_returns_404_json_not_the_spa()
    {
        var response = await _client.GetAsync("/api/nope");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
