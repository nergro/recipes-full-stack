using System.ComponentModel.DataAnnotations;

namespace Recipes.Api;

public record RecipeInput([Required, StringLength(200)] string Title, [Required, MinLength(1)] List<string> Ingredients, List<string>? Steps, List<string>? Tags);
public record RecipeResponse(int Id, string Title, List<string> Ingredients, DateTime CreatedAt, DateTime UpdatedAt, List<string> Steps, List<string> Tags)
{
    public static RecipeResponse From(Recipe r) =>
        new(r.Id, r.Title, r.Ingredients, r.CreatedAt, r.UpdatedAt, r.Steps, r.Tags);
}
public record RecipeSummary(int Id, string Title, List<string> Tags, DateTime UpdatedAt);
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
    public void RefreshSearchText() =>
        SearchText = TextNormalizer.ForSearch(Title + " " + string.Join(" ", Ingredients));

}