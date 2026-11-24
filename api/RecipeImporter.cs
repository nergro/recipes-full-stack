using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Recipes.Api;

/// <summary>
/// A recipe read from another website, for the user to check and save (nothing is stored yet).
/// SuggestedTags are the site's categories; the form offers them instead of filling them in.
/// </summary>
public record RecipeDraft(
    string Title,
    List<string> Ingredients,
    List<string> Steps,
    int? Servings,
    List<string> SuggestedTags,
    string? ImageUrl,
    string SourceUrl);

/// <summary>
/// Reads the schema.org "Recipe" data that most recipe sites embed for search engines
/// (a &lt;script type="application/ld+json"&gt; block). No AI, no guessing from the page layout.
/// </summary>
public static partial class RecipeImporter
{
    public static RecipeDraft? Parse(string html, Uri pageUrl)
    {
        foreach (Match block in JsonLdScript().Matches(html))
        {
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(block.Groups[1].Value, new JsonDocumentOptions
                {
                    AllowTrailingCommas = true,
                    CommentHandling = JsonCommentHandling.Skip,
                });
            }
            catch (JsonException)
            {
                continue; // some sites have broken JSON-LD; try the next block
            }

            using (document)
            {
                if (FindRecipe(document.RootElement, depth: 0) is { } recipe && ToDraft(recipe, pageUrl) is { } draft)
                {
                    return draft;
                }
            }
        }
        return null;
    }

    private static RecipeDraft? ToDraft(JsonElement recipe, Uri pageUrl)
    {
        var title = Truncate(CleanText(StringProperty(recipe, "name")), 200);
        if (title == "")
        {
            return null;
        }

        var ingredients = Strings(recipe, "recipeIngredient")
            .Concat(Strings(recipe, "ingredients")) // old schema.org name, still used by some sites
            .Select(CleanText)
            .Where(s => s != "")
            .ToList();

        return new RecipeDraft(
            title,
            ingredients,
            recipe.TryGetProperty("recipeInstructions", out var instructions) ? Steps(instructions) : [],
            Yield(recipe),
            SuggestedTags(recipe),
            Image(recipe, pageUrl),
            pageUrl.ToString());
    }

    // The Recipe can be the whole block, inside an array, inside "@graph", or nested under
    // another object (e.g. a WebPage's "mainEntity").
    private static JsonElement? FindRecipe(JsonElement element, int depth)
    {
        if (depth > 6)
        {
            return null;
        }

        if (element.ValueKind == JsonValueKind.Object)
        {
            if (IsRecipe(element))
            {
                return element;
            }
            foreach (var property in element.EnumerateObject())
            {
                if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array
                    && FindRecipe(property.Value, depth + 1) is { } found)
                {
                    return found;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (FindRecipe(item, depth + 1) is { } found)
                {
                    return found;
                }
            }
        }
        return null;
    }

    // "@type": "Recipe" or ["Recipe", "NewsArticle"]
    private static bool IsRecipe(JsonElement element) =>
        element.TryGetProperty("@type", out var type)
        && (type.ValueKind == JsonValueKind.String ? IsRecipeType(type.GetString())
            : type.ValueKind == JsonValueKind.Array && type.EnumerateArray().Any(t => IsRecipeType(t.GetString())));

    private static bool IsRecipeType(string? type) =>
        type is not null && (type == "Recipe" || type.EndsWith("/Recipe", StringComparison.Ordinal));

    // ---------- Steps ----------

    // recipeInstructions comes in many shapes: one string (sometimes with HTML or "1. … 2. …" run
    // together), a list of strings, a list of HowToStep objects, or HowToSections containing steps.
    private static List<string> Steps(JsonElement instructions)
    {
        var steps = new List<string>();
        AddSteps(instructions, steps, depth: 0);
        return steps;
    }

    private static void AddSteps(JsonElement element, List<string> steps, int depth)
    {
        if (depth > 4)
        {
            return;
        }

        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                steps.AddRange(SplitSteps(element.GetString() ?? ""));
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    AddSteps(item, steps, depth + 1);
                }
                break;
            case JsonValueKind.Object:
                if (element.TryGetProperty("itemListElement", out var items)) // HowToSection
                {
                    AddSteps(items, steps, depth + 1);
                }
                else // HowToStep (text) or HowToDirection; fall back to name
                {
                    var text = StringProperty(element, "text");
                    steps.AddRange(SplitSteps(text != "" ? text : StringProperty(element, "name")));
                }
                break;
        }
    }

    private static IEnumerable<string> SplitSteps(string text)
    {
        // Line breaks from HTML first, so they survive removing the tags.
        var withBreaks = BreakTag().Replace(WebUtility.HtmlDecode(text), "\n");
        var lines = CleanText(withBreaks, keepNewlines: true)
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        // One line with numbered steps run together: "1. Cut the onion.2. Fry it."
        if (lines.Length == 1)
        {
            lines = RunTogetherNumber().Split(lines[0])
                .Select(s => s.Trim())
                .Where(s => s != "")
                .ToArray();
        }

        // The app numbers steps itself, so drop "1.", "2)", "Step 3:" at the start.
        return lines.Select(line => LeadingNumber().Replace(line, "").Trim()).Where(line => line != "");
    }

    // ---------- Other fields ----------

    // recipeYield: 6, "6", "6 porcijos", ["6", "6 servings"]. Only the first number counts.
    private static int? Yield(JsonElement recipe)
    {
        if (!recipe.TryGetProperty("recipeYield", out var value))
        {
            return null;
        }

        var candidates = value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().ToList() : [value];
        foreach (var candidate in candidates)
        {
            int? number = candidate.ValueKind switch
            {
                JsonValueKind.Number when candidate.TryGetDecimal(out var d) => (int)Math.Round(d),
                JsonValueKind.String when FirstNumber().Match(candidate.GetString() ?? "") is { Success: true } m
                    => int.Parse(m.Value),
                _ => null,
            };
            if (number is >= 1 and <= 100)
            {
                return number;
            }
        }
        return null;
    }

    // recipeCategory / recipeCuisine / keywords, as short lowercase tags.
    private static List<string> SuggestedTags(JsonElement recipe) =>
        new[] { "recipeCategory", "recipeCuisine", "keywords" }
            .SelectMany(name => Strings(recipe, name))
            .SelectMany(s => s.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Select(s => CleanText(s).ToLowerInvariant())
            .Where(s => s.Length is > 1 and <= 30)
            .Distinct()
            .Take(8)
            .ToList();

    // image: "url", ["url", ...], {"url": ...}, [{"url": ...}]. Relative URLs resolve against the page.
    private static string? Image(JsonElement recipe, Uri pageUrl)
    {
        if (!recipe.TryGetProperty("image", out var image))
        {
            return null;
        }

        var first = image.ValueKind == JsonValueKind.Array ? image.EnumerateArray().FirstOrDefault() : image;
        var url = first.ValueKind switch
        {
            JsonValueKind.String => first.GetString(),
            JsonValueKind.Object => StringProperty(first, "url") is { Length: > 0 } u ? u : StringProperty(first, "contentUrl"),
            _ => null,
        };

        return Uri.TryCreate(pageUrl, url?.Trim(), out var absolute)
            && (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps)
            ? absolute.ToString()
            : null;
    }

    // ---------- JSON and text helpers ----------

    private static string StringProperty(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    // A string, or an array of strings (other values are skipped).
    private static IEnumerable<string> Strings(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return [];
        }
        if (value.ValueKind == JsonValueKind.String)
        {
            return [value.GetString() ?? ""];
        }
        if (value.ValueKind == JsonValueKind.Array)
        {
            return value.EnumerateArray()
                .Where(v => v.ValueKind == JsonValueKind.String)
                .Select(v => v.GetString() ?? "")
                .ToList();
        }
        return [];
    }

    // Decode entities (some sites encode twice: "&amp;quot;"), drop tags, tidy whitespace.
    private static string CleanText(string text) => CleanText(text, keepNewlines: false);

    private static string CleanText(string text, bool keepNewlines)
    {
        var decoded = WebUtility.HtmlDecode(WebUtility.HtmlDecode(text));
        var noTags = Tag().Replace(decoded, " ");
        var spaces = keepNewlines ? SpacesExceptNewline().Replace(noTags, " ") : Whitespace().Replace(noTags, " ");
        // Removing an inline tag leaves a space before punctuation: "the <b>onion</b>." → "the onion ."
        return SpaceBeforePunctuation().Replace(spaces, "$1").Trim();
    }

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max].TrimEnd();

    [GeneratedRegex("""<script[^>]*type\s*=\s*["']?application/ld\+json["']?[^>]*>(.*?)</script>""",
        RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex JsonLdScript();

    [GeneratedRegex(@"<br\s*/?>|</p>|</li>|</div>", RegexOptions.IgnoreCase)]
    private static partial Regex BreakTag();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"[^\S\n]+")]
    private static partial Regex SpacesExceptNewline();

    [GeneratedRegex(@"[^\S\n]+([.,;:!?)])")]
    private static partial Regex SpaceBeforePunctuation();

    // A step number at the start, or right after the end of the previous sentence, followed by a
    // capital letter: "^1. Cut", "…gabalėliais.2. Keptuvėje". "Add 2 eggs" doesn't match.
    [GeneratedRegex(@"(?:^|(?<=[.!?…)]))\s*\d{1,2}[.)]\s*(?=\p{Lu})")]
    private static partial Regex RunTogetherNumber();

    [GeneratedRegex(@"^(?:(?:step|žingsnis)\s*)?\d{1,2}\s*[.):]\s*", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingNumber();

    [GeneratedRegex(@"\d+")]
    private static partial Regex FirstNumber();
}
