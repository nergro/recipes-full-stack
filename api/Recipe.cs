using System.ComponentModel.DataAnnotations;

namespace Recipes.Api;

public record RecipeInput([Required, StringLength(200)] string Title, [Required, MinLength(1)] List<string> Ingredients, List<string>? Steps, List<string>? Tags, [Range(1, 100)] int? Servings,
    [StringLength(2000)] string? SourceUrl = null);
public record RecipeResponse(int Id, string Title, List<string> Ingredients, DateTime CreatedAt, DateTime UpdatedAt, List<string> Steps, List<string> Tags, string? PhotoUrl, int? Servings, string? SourceUrl, bool Favourite)
{
    public static RecipeResponse From(Recipe r) =>
        new(r.Id, r.Title, r.Ingredients, r.CreatedAt, r.UpdatedAt, r.Steps, r.Tags, RecipeExtensions.PhotoUrlFor(r.PhotoFileName), r.Servings, r.SourceUrl, r.Favourite);
}

// The star on a recipe. Separate from RecipeInput, so saving the edit form doesn't touch it.
public record FavouriteInput([Required] bool? Favourite);

// Recipe import: the page to read, or the photo to download.
public record ImportRequest([Required] string? Url);
public record RecipeSummary(int Id, string Title, List<string> Tags, DateTime UpdatedAt, string? PhotoUrl, int? Servings, bool Favourite)
{
    public static RecipeSummary From(Recipe r) =>
        new(r.Id, r.Title, r.Tags, r.UpdatedAt, RecipeExtensions.PhotoUrlFor(r.PhotoFileName), r.Servings, r.Favourite);
}
public record TagCount(string Tag, int Count);
public class Recipe
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public List<string> Ingredients { get; set; } = [];
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<string> Steps { get; set; } = [];
    public List<string> Tags { get; set; } = [];
    public string SearchText { get; set; } = "";
    public string? PhotoFileName { get; set; }
    public int? Servings { get; set; } // null = not specified (all recipes created before this field)
    public string? SourceUrl { get; set; } // the page it was imported from (or typed in)
    public bool Favourite { get; set; } // suggested more often in meal plans
    public void RefreshSearchText() =>
        SearchText = TextNormalizer.ForSearch(Title + " " + string.Join(" ", Ingredients));
}

public static class RecipeExtensions
{
    public static string? PhotoUrlFor(string? fileName) =>
        fileName is null ? null : $"/photos/{fileName}";
}