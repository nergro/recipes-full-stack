namespace Recipes.Api.Tests;

public class MealSuggesterTests
{
    private static SuggestCandidate Recipe(int id, string title, string[]? tags = null, bool favourite = false, bool recent = false) =>
        new(id, title, [.. tags ?? []], favourite, recent);

    private static MealSuggester Suggester(IEnumerable<SuggestCandidate> candidates, int seed = 1, int[]? avoid = null) =>
        new(candidates, avoid ?? [], new Random(seed));

    [Theory]
    [InlineData("Vištienos sriuba su makaronais", "", "poultry")]
    [InlineData("Kalakutienos kepsneliai", "", "poultry")]
    [InlineData("Kiaulienos guliašas", "", "pork")]
    [InlineData("Šonkauliai", "grill", "pork")]
    [InlineData("Makaronai su malta jautiena", "", "beef")]
    [InlineData("Lašiša su ryžiais", "", "fish")]
    [InlineData("Kepsniai", "žuvis", "fish")]
    [InlineData("Barščiai", "sriuba,vegetariška", "vegetarian")]
    [InlineData("Cepelinai", "lietuviška", null)]
    public void Protein_comes_from_the_title_or_tags(string title, string tags, string? protein)
    {
        Assert.Equal(protein, MealSuggester.ProteinOf(title, tags.Split(',', StringSplitOptions.RemoveEmptyEntries)));
    }

    [Theory]
    [InlineData("Greitas apverstas karamelizuotų kriaušių pyragas", "", false)]
    [InlineData("Varškėtukai", "vegetariška,pusryčiai", false)]
    [InlineData("Šokoladinis tortas", "", false)]
    [InlineData("Cepelinai su mėsa", "kiauliena", true)]
    [InlineData("Tortilijos su vištiena", "", true)]
    [InlineData("Bulviniai blynai", "", true)]
    public void Desserts_and_breakfasts_are_not_dinners(string title, string tags, bool dinner)
    {
        Assert.Equal(dinner, MealSuggester.IsMainMeal(title, tags.Split(',', StringSplitOptions.RemoveEmptyEntries)));
    }

    [Fact]
    public void Never_picks_the_same_recipe_twice_and_stops_when_out_of_recipes()
    {
        var suggester = Suggester([Recipe(1, "Cepelinai"), Recipe(2, "Balandėliai"), Recipe(3, "Pyragas")]);

        var picks = new[] { suggester.Pick(0), suggester.Pick(1), suggester.Pick(2) };

        Assert.Equal([1, 2], picks.Take(2).Select(p => p!.Id).Order());
        Assert.Null(picks[2]); // the pie isn't a dinner
    }

    [Fact]
    public void Skips_recipes_already_in_the_plan()
    {
        var suggester = Suggester([Recipe(1, "Cepelinai"), Recipe(2, "Balandėliai")]);
        suggester.AddExisting(0, 1, "Cepelinai", []);

        Assert.Equal(2, suggester.Pick(1)!.Id);
        Assert.Null(suggester.Pick(2));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Prefers_recipes_not_cooked_recently_then_falls_back_to_them(int seed)
    {
        var suggester = Suggester([Recipe(1, "Cepelinai", recent: true), Recipe(2, "Balandėliai")], seed);

        Assert.Equal(2, suggester.Pick(0)!.Id);
        Assert.Equal(1, suggester.Pick(1)!.Id); // better than nothing
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Replaced_suggestions_come_last(int seed)
    {
        var suggester = Suggester([Recipe(1, "Cepelinai"), Recipe(2, "Balandėliai", recent: true)], seed, avoid: [1]);

        Assert.Equal(2, suggester.Pick(0)!.Id); // even a recent recipe beats the one just replaced
        Assert.Equal(1, suggester.Pick(1)!.Id);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Avoids_the_same_protein_on_neighbouring_days(int seed)
    {
        var suggester = Suggester([Recipe(1, "Kiaulienos guliašas"), Recipe(2, "Jautienos troškinys")], seed);
        suggester.AddExisting(2, null, "Kiaulienos kepsnys (iš lamaistas)", null);

        Assert.Equal(2, suggester.Pick(1)!.Id); // day 2 is pork, so not pork on day 1
        Assert.Equal(1, suggester.Pick(5)!.Id); // only pork left: fine, nothing else to pick
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void At_most_two_meals_of_one_protein_while_there_are_others(int seed)
    {
        var suggester = Suggester([Recipe(1, "Kiaulienos guliašas"), Recipe(2, "Vištienos suktinukai")], seed);
        suggester.AddExisting(0, null, "Šonkauliai", null);
        suggester.AddExisting(6, null, "Kiaulienos kepsnys", null);

        Assert.Equal(2, suggester.Pick(3)!.Id);
    }

    [Fact]
    public void Favourites_are_picked_more_often()
    {
        var favourite = 0;
        for (var seed = 0; seed < 400; seed++)
        {
            var suggester = Suggester([Recipe(1, "Cepelinai", favourite: true), Recipe(2, "Balandėliai")], seed);
            if (suggester.Pick(0)!.Id == 1)
            {
                favourite++;
            }
        }

        Assert.InRange(favourite, 260, 340); // 3 to 1 → about 300 of 400
    }
}
