using System.ComponentModel.DataAnnotations;

namespace Recipes.Api;

public record RecipeInput([Required, StringLength(200)] string Title, [Required, MinLength(1)] List<string> Ingredients);
public record RecipeResponse(int Id, string Title, List<string> Ingredients, DateTime CreatedAt, DateTime UpdatedAt)
{
    public static RecipeResponse From(Recipe r) =>
        new(r.Id, r.Title, r.Ingredients, r.CreatedAt, r.UpdatedAt);
}


public class Recipe
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public List<string> Ingredients { get; set; } = [];
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}