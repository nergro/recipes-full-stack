using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;

namespace Recipes.Api.Tests;

// A separate class gets its own factory, so its own API, database and photos folder.
// xUnit runs this class in parallel with RecipeEndpointsTests.
public class PhotoEndpointsTests(RecipesApiFactory factory) : IClassFixture<RecipesApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    private string PhotoPath(string photoUrl) =>
        Path.Combine(factory.DataDir, "photos", Path.GetFileName(photoUrl));

    [Fact]
    public async Task Upload_returns_photoUrl_that_loads()
    {
        var recipe = await _client.CreateRecipeAsync("With photo");

        var upload = await _client.UploadPhotoAsync(recipe.Id);

        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var updated = await upload.Content.ReadFromJsonAsync<RecipeResponse>();
        Assert.NotNull(updated?.PhotoUrl);
        Assert.StartsWith("/photos/", updated.PhotoUrl);

        var image = await _client.GetAsync(updated.PhotoUrl);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/jpeg", image.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task List_includes_photoUrl()
    {
        var recipe = await _client.CreateRecipeAsync("Listed with photo");
        await _client.UploadPhotoAsync(recipe.Id);

        var list = await _client.GetFromJsonAsync<List<RecipeSummary>>("/api/recipes");

        var summary = Assert.Single(list!, r => r.Id == recipe.Id);
        Assert.NotNull(summary.PhotoUrl);
    }

    [Theory]
    [InlineData("text/plain")]
    [InlineData("application/pdf")]
    public async Task Non_image_returns_400_and_saves_nothing(string contentType)
    {
        var recipe = await _client.CreateRecipeAsync("Wrong type");
        var filesBefore = Directory.GetFiles(Path.Combine(factory.DataDir, "photos")).Length;

        var upload = await _client.UploadPhotoAsync(recipe.Id, contentType);

        Assert.Equal(HttpStatusCode.BadRequest, upload.StatusCode);
        var problem = await upload.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Contains("file", problem!.Errors.Keys);
        Assert.Equal(filesBefore, Directory.GetFiles(Path.Combine(factory.DataDir, "photos")).Length);
    }

    [Fact]
    public async Task Empty_file_returns_400()
    {
        var recipe = await _client.CreateRecipeAsync("Empty file");

        var upload = await _client.UploadPhotoAsync(recipe.Id, bytes: []);

        Assert.Equal(HttpStatusCode.BadRequest, upload.StatusCode);
    }

    [Fact]
    public async Task File_over_20MB_returns_400()
    {
        var recipe = await _client.CreateRecipeAsync("Huge file");

        var upload = await _client.UploadPhotoAsync(recipe.Id, bytes: new byte[21 * 1024 * 1024]);

        Assert.Equal(HttpStatusCode.BadRequest, upload.StatusCode);
    }

    [Fact]
    public async Task Upload_to_missing_recipe_returns_404()
    {
        var upload = await _client.UploadPhotoAsync(999999);

        Assert.Equal(HttpStatusCode.NotFound, upload.StatusCode);
    }

    [Fact]
    public async Task Replacing_a_photo_deletes_the_old_file()
    {
        var recipe = await _client.CreateRecipeAsync("Replace photo");
        var first = await (await _client.UploadPhotoAsync(recipe.Id)).Content.ReadFromJsonAsync<RecipeResponse>();

        var second = await (await _client.UploadPhotoAsync(recipe.Id)).Content.ReadFromJsonAsync<RecipeResponse>();

        Assert.NotEqual(first!.PhotoUrl, second!.PhotoUrl);
        Assert.False(File.Exists(PhotoPath(first.PhotoUrl!)), "old photo file should be deleted");
        Assert.True(File.Exists(PhotoPath(second.PhotoUrl!)), "new photo file should exist");
    }

    [Fact]
    public async Task Deleting_the_photo_removes_the_file()
    {
        var recipe = await _client.CreateRecipeAsync("Delete photo");
        var withPhoto = await (await _client.UploadPhotoAsync(recipe.Id)).Content.ReadFromJsonAsync<RecipeResponse>();
        Assert.True(File.Exists(PhotoPath(withPhoto!.PhotoUrl!)));

        var delete = await _client.DeleteAsync($"/api/recipes/{recipe.Id}/photo");

        Assert.True(delete.IsSuccessStatusCode);
        Assert.False(File.Exists(PhotoPath(withPhoto.PhotoUrl!)));
        var after = await _client.GetFromJsonAsync<RecipeResponse>($"/api/recipes/{recipe.Id}");
        Assert.Null(after!.PhotoUrl);
    }

    [Fact]
    public async Task Deleting_the_recipe_removes_its_photo_file()
    {
        var recipe = await _client.CreateRecipeAsync("Delete recipe with photo");
        var withPhoto = await (await _client.UploadPhotoAsync(recipe.Id)).Content.ReadFromJsonAsync<RecipeResponse>();

        var delete = await _client.DeleteAsync($"/api/recipes/{recipe.Id}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.False(File.Exists(PhotoPath(withPhoto!.PhotoUrl!)));
    }
}
