namespace Recipes.Api;

public class RecipeStore
{
    private readonly Lock _lock = new();
    private readonly List<Recipe> _recipes = new()
    {
        new Recipe(1, "Spaghetti Bolognese", new[] { "spaghetti", "ground beef", "tomato sauce" }),
        new Recipe(2, "Chicken Curry", new[] { "chicken", "curry powder", "coconut milk" }),
        new Recipe(3, "Vegetable Stir Fry", new[] { "broccoli", "carrots", "bell peppers", "soy sauce" })
    };

    private int _nextId = 4;

    public IReadOnlyList<Recipe> GetAll()
    {
        lock (_lock)
        {
            return _recipes.ToList();
        }
    }

    public Recipe? GetById(int id)
    {
        lock (_lock)
        {
            return _recipes.FirstOrDefault(r => r.Id == id);
        }
    }

    public Recipe Add(CreateRecipe input)
    {
        lock (_lock)
        {
            var id = _nextId++;
            var recipe = new Recipe(id, input.Title, input.Ingredients);
            _recipes.Add(recipe);

            return recipe;
        }
    }
}