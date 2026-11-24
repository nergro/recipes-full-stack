namespace Recipes.Api;

// A recipe the suggester can pick. Recent = cooked in another plan within RecentDays of this one.
public record SuggestCandidate(int Id, string Title, List<string> Tags, bool Favourite, bool Recent)
{
    public string? Protein { get; } = MealSuggester.ProteinOf(Title, Tags);
}

// Picks recipes for a plan's dinners, one day at a time. Rules, most important first:
//   1. never a recipe that's already in the plan
//   2. prefer recipes not cooked in the last RecentDays, and not the ones Suggest just replaced
//   3. vary the main protein: not the same as the day before or after, at most MaxSameProtein a plan
//   4. favourites are FavouriteWeight times as likely
// Each rule gives way when following it would leave nothing to pick.
public class MealSuggester
{
    public const int RecentDays = 21;
    public const int MaxSameProtein = 2;
    public const int FavouriteWeight = 3;

    private readonly IReadOnlyList<SuggestCandidate> _candidates;
    private readonly HashSet<int> _avoid;
    private readonly Random _random;
    private readonly HashSet<int> _used = [];
    private readonly List<(int Day, string Protein)> _cooked = [];

    /// <param name="avoid">Recipes to pick only as a last resort (the suggestions being replaced).</param>
    public MealSuggester(IEnumerable<SuggestCandidate> candidates, IEnumerable<int> avoid, Random random)
    {
        _candidates = candidates.Where(c => IsMainMeal(c.Title, c.Tags)).ToList();
        _avoid = avoid.ToHashSet();
        _random = random;
    }

    /// <summary>A meal already in the plan: its recipe isn't picked again, and its protein counts.</summary>
    public void AddExisting(int day, int? recipeId, string title, IEnumerable<string>? tags)
    {
        if (recipeId is int id)
        {
            _used.Add(id);
        }
        if (ProteinOf(title, tags ?? []) is string protein)
        {
            _cooked.Add((day, protein));
        }
    }

    /// <summary>Never pick this recipe (the one being swapped out).</summary>
    public void Exclude(int recipeId) => _used.Add(recipeId);

    public SuggestCandidate? Pick(int day)
    {
        var available = _candidates.Where(c => !_used.Contains(c.Id)).ToList();
        List<SuggestCandidate>[] tiers =
        [
            available.Where(c => !c.Recent && !_avoid.Contains(c.Id)).ToList(),
            available.Where(c => !_avoid.Contains(c.Id)).ToList(),
            available,
        ];

        foreach (var tier in tiers)
        {
            List<SuggestCandidate>[] byVariety =
            [
                tier.Where(c => !SameAsNeighbour(c, day) && !TooMany(c)).ToList(),
                tier.Where(c => !SameAsNeighbour(c, day)).ToList(),
                tier,
            ];
            var pool = byVariety.FirstOrDefault(p => p.Count > 0);
            if (pool is null)
            {
                continue;
            }

            var pick = WeightedPick(pool);
            AddExisting(day, pick.Id, pick.Title, pick.Tags);
            return pick;
        }

        return null;
    }

    private bool SameAsNeighbour(SuggestCandidate c, int day) =>
        c.Protein is not null && _cooked.Any(m => m.Protein == c.Protein && Math.Abs(m.Day - day) <= 1);

    private bool TooMany(SuggestCandidate c) =>
        c.Protein is not null && _cooked.Count(m => m.Protein == c.Protein) >= MaxSameProtein;

    private SuggestCandidate WeightedPick(List<SuggestCandidate> pool)
    {
        var total = pool.Sum(Weight);
        var roll = _random.Next(total);
        foreach (var c in pool)
        {
            roll -= Weight(c);
            if (roll < 0)
            {
                return c;
            }
        }
        return pool[^1];
    }

    private static int Weight(SuggestCandidate c) => c.Favourite ? FavouriteWeight : 1;

    // ---------- Reading recipes ----------

    // Word beginnings (accents removed) that name the main protein, in the title or a tag.
    // "kiaulien" matches kiauliena, kiaulienos, kiaulieną...
    private static readonly (string Protein, string[] Stems)[] Proteins =
    [
        ("poultry", ["vistien", "vista", "visciuk", "kalakut", "antien", "chicken", "turkey"]),
        ("pork", ["kiaulien", "sonin", "sonkaul", "kumpi", "desrel", "pork", "bacon"]),
        ("beef", ["jautien", "versien", "beef", "steak"]),
        ("fish", ["zuv", "lasis", "menk", "silk", "tun", "upetak", "krevet", "fish", "salmon", "cod", "tuna", "shrimp"]),
        ("lamb", ["avien", "erien", "lamb"]),
        ("vegetarian", ["vegetar", "vegan", "lesiu", "avinzirn"]),
    ];

    // Not a dinner: desserts, baking, breakfast, drinks.
    private static readonly string[] NotDinnerStems =
    [
        "desert", "dessert", "pyrag", "tortas", "torto", "sausain", "keksiuk", "pusryc", "breakfast", "gerim", "kokteil",
        "drink", "cake", "cookie", "uogien", "padaz",
    ];

    public static string? ProteinOf(string title, IEnumerable<string> tags)
    {
        var words = Words(title, tags);
        foreach (var (protein, stems) in Proteins)
        {
            if (words.Any(w => stems.Any(w.StartsWith)))
            {
                return protein;
            }
        }
        return null;
    }

    public static bool IsMainMeal(string title, IEnumerable<string> tags) =>
        !Words(title, tags).Any(w => NotDinnerStems.Any(w.StartsWith));

    private static List<string> Words(string title, IEnumerable<string> tags) =>
        TextNormalizer.ForSearch(title + " " + string.Join(" ", tags))
            .Split([' ', ',', '.', '-', '(', ')', '/', '!', '?', ':', ';', '"', '\''], StringSplitOptions.RemoveEmptyEntries)
            .ToList();
}
