namespace Recipes.Api;

public record Recipe(int Id, string Title, string[] Ingredients);

public record CreateRecipe(string Title, string[] Ingredients);
