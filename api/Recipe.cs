namespace Recipes.Api;

public record CreateRecipe(string Title, string[] Ingredients);


public class Recipe
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public List<string> Ingredients { get; set; } = [];


}