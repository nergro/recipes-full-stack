using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;

namespace Recipes.Api;

// A recipe on another site that we might like to try. Nothing is saved until it's imported.
public record RecipeIdea(string Title, string Url, string? ImageUrl);

public record RecipeIdeaResponse(string Title, string Url, string? ImageUrl, string? Protein);

// Reads recipe ideas from lamaistas.lt category listings. The site has no feed of recipes, so this
// reads the listing cards (link + photo + title). If the site changes its markup, the parser finds
// nothing and the plan page says so; nothing else depends on it.
public partial class RecipeIdeas(WebFetcher web, IMemoryCache cache)
{
    public const string Site = "https://www.lamaistas.lt";
    const long MaxListingBytes = 2 * 1024 * 1024;

    // Dinner-like categories, and how many listing pages (44 recipes each) to pick from.
    // The newest pages come first; deeper pages are older recipes.
    public static readonly (string Slug, int Pages)[] Categories =
    [
        ("karsti-patiekalai", 30),
        ("troskiniai", 15),
        ("apkepai", 20),
        ("sriubos", 20),
        ("sveiki-receptai", 20),
    ];

    public static Uri PageUrl(string slug, int page) => new($"{Site}/receptai/{slug}/{page}");

    /// <summary>One random page from each of two random categories (cached for a day per page).</summary>
    public async Task<List<RecipeIdea>> FetchAsync(Random random, CancellationToken ct)
    {
        var ideas = new List<RecipeIdea>();
        foreach (var (slug, pages) in Categories.OrderBy(_ => random.Next()).Take(2))
        {
            ideas.AddRange(await LoadPageAsync(slug, random.Next(1, pages + 1), ct));
        }
        return ideas.DistinctBy(i => i.Url).ToList();
    }

    private async Task<List<RecipeIdea>> LoadPageAsync(string slug, int page, CancellationToken ct)
    {
        var url = PageUrl(slug, page);
        if (cache.TryGetValue(url, out List<RecipeIdea>? cached) && cached is not null)
        {
            return cached;
        }

        // Asking like the site's own "show more" button returns just that page's cards
        // (without it, page N is the whole page with pages 1 to N on it).
        var content = await web.GetAsync(url, "text/html", MaxListingBytes, ct,
            headers => headers.Add("X-Requested-With", "XMLHttpRequest"));
        var ideas = ParseListing(content.Text(), content.Url);
        if (ideas.Count == 0 && page > 1)
        {
            return await LoadPageAsync(slug, 1, ct); // past the category's last page
        }

        cache.Set(url, ideas, TimeSpan.FromDays(1));
        return ideas;
    }

    /// <summary>Every recipe card on a listing: a link to /receptas/… with a photo and a title.</summary>
    public static List<RecipeIdea> ParseListing(string html, Uri pageUrl)
    {
        var ideas = new List<RecipeIdea>();
        foreach (Match card in CardRegex().Matches(html))
        {
            if (!Uri.TryCreate(pageUrl, WebUtility.HtmlDecode(card.Groups["href"].Value), out var link)
                || link.Scheme != Uri.UriSchemeHttps && link.Scheme != Uri.UriSchemeHttp)
            {
                continue;
            }

            var body = card.Groups["body"].Value;
            var img = ImgRegex().Match(body);
            var title = Clean(TitleRegex().Match(body).Groups["text"].Value);
            if (title == "" && img.Success)
            {
                title = Clean(AltRegex().Match(img.Value).Groups["alt"].Value);
            }
            if (title == "")
            {
                continue;
            }

            string? image = null;
            if (img.Success && Uri.TryCreate(pageUrl, WebUtility.HtmlDecode(img.Groups["src"].Value), out var src)
                && src.Scheme == Uri.UriSchemeHttps)
            {
                image = src.ToString();
            }
            ideas.Add(new RecipeIdea(title, link.ToString(), image));
        }
        return ideas.DistinctBy(i => i.Url).ToList();
    }

    private static string Clean(string text) =>
        WhitespaceRegex().Replace(WebUtility.HtmlDecode(TagRegex().Replace(text, " ")), " ").Trim();

    [GeneratedRegex("""<a\s[^>]*href="(?<href>[^"]*/receptas/[^"]+)"[^>]*>(?<body>.*?)</a>""", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex CardRegex();

    [GeneratedRegex("""<img\s[^>]*?src="(?<src>[^"]+)"[^>]*>""", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ImgRegex();

    [GeneratedRegex("""\balt="(?<alt>[^"]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex AltRegex();

    [GeneratedRegex("""<div class="title">(?<text>.*?)</div>\s*</div>""", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex TitleRegex();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
