using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Recipes.Api;

public static class RecipeEndpoints
{
    public static void MapRecipeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/recipes");

        group.MapGet("/", async (string? q, string? tag, RecipesDb db) =>
        {
            IQueryable<Recipe> query = db.Recipes.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = TextNormalizer.ForSearch(q);
                query = query.Where(r => r.SearchText.Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(tag))
            {
                var t = tag.Trim().ToLowerInvariant(); // same cleanup as stored tags
                query = query.Where(r => r.Tags.Contains(t));
            }

            var recipes = await query
                .OrderByDescending(r => r.UpdatedAt)
                .Select(r => new RecipeSummary(r.Id, r.Title, r.Tags, r.UpdatedAt,
                    RecipeExtensions.PhotoUrlFor(r.PhotoFileName), r.Servings, r.Favourite))
                .ToListAsync();

            return TypedResults.Ok(recipes);
        });

        group.MapGet("/{id:int}", async Task<Results<Ok<RecipeResponse>, NotFound>> (int id, RecipesDb db) =>
        {
            var recipe = await db.Recipes.FindAsync(id);
            return recipe is null ? TypedResults.NotFound() : TypedResults.Ok(RecipeResponse.From(recipe));
        });

        group.MapPost("/", async Task<Results<Created<RecipeResponse>, ValidationProblem>> (RecipeInput input, RecipesDb db) =>
            {
                if (!TryCleanSourceUrl(input.SourceUrl, out var sourceUrl))
                {
                    return InvalidSourceUrl();
                }

                var now = DateTime.UtcNow;
                var newRecipe = new Recipe
                {
                    Title = input.Title,
                    Ingredients = input.Ingredients.ToList(),
                    CreatedAt = now,
                    UpdatedAt = now,
                    Steps = CleanSteps(input.Steps),
                    Tags = CleanTags(input.Tags),
                    Servings = input.Servings,
                    SourceUrl = sourceUrl,
                };
                newRecipe.RefreshSearchText();

                db.Recipes.Add(newRecipe);
                await db.SaveChangesAsync();

                return TypedResults.Created($"/api/recipes/{newRecipe.Id}", RecipeResponse.From(newRecipe));
            })
            .ProducesValidationProblem();

        group.MapPut("/{id:int}",
                async Task<Results<Ok<RecipeResponse>, NotFound, ValidationProblem>> (int id, RecipeInput input, RecipesDb db) =>
                {
                    var recipe = await db.Recipes.FindAsync(id);
                    if (recipe is null)
                    {
                        return TypedResults.NotFound();
                    }
                    if (!TryCleanSourceUrl(input.SourceUrl, out var sourceUrl))
                    {
                        return InvalidSourceUrl();
                    }

                    recipe.Title = input.Title;
                    recipe.Ingredients = input.Ingredients.ToList();
                    recipe.UpdatedAt = DateTime.UtcNow;
                    recipe.Steps = CleanSteps(input.Steps);
                    recipe.Tags = CleanTags(input.Tags);
                    recipe.Servings = input.Servings;
                    recipe.SourceUrl = sourceUrl;
                    recipe.RefreshSearchText();

                    await db.SaveChangesAsync();

                    return TypedResults.Ok(RecipeResponse.From(recipe));
                })
            .ProducesValidationProblem();

        // UpdatedAt stays: starring a recipe shouldn't move it to the top of the list.
        group.MapPut("/{id:int}/favourite",
                async Task<Results<Ok<RecipeResponse>, NotFound>> (int id, FavouriteInput input, RecipesDb db) =>
                {
                    var recipe = await db.Recipes.FindAsync(id);
                    if (recipe is null)
                    {
                        return TypedResults.NotFound();
                    }

                    recipe.Favourite = input.Favourite!.Value; // [Required] already rejected null
                    await db.SaveChangesAsync();
                    return TypedResults.Ok(RecipeResponse.From(recipe));
                })
            .ProducesValidationProblem();

        group.MapDelete("/{id:int}",
            async Task<Results<NoContent, NotFound>> (int id, RecipesDb db, PhotoStorage photos,
                CancellationToken ct, ILogger<Program> logger) =>
            {
                var recipe = await db.Recipes.FindAsync(id, ct);
                if (recipe is null)
                {
                    return TypedResults.NotFound();
                }

                db.Recipes.Remove(recipe);
                await db.SaveChangesAsync();
                photos.Delete(recipe.PhotoFileName); // delete the photo file if it exists
                logger.LogInformation("Recipe {RecipeId} deleted", id);

                return TypedResults.NoContent();
            });

        group.MapPost("/{id:int}/photo", async Task<Results<Ok<RecipeResponse>, NotFound, ValidationProblem>> (
                int id, IFormFile file, RecipesDb db, PhotoStorage photos, CancellationToken ct, ILogger<Program> logger) =>
            {
                var recipe = await db.Recipes.FindAsync(id, ct);
                if (recipe is null)
                {
                    return TypedResults.NotFound();
                }

                if (!PhotoStorage.IsSupported(file.ContentType))
                {
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["file"] = ["Only JPEG, PNG or WebP images are allowed."]
                    });
                }

                if (file.Length > PhotoStorage.MaxBytes || file.Length == 0)
                {
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["file"] = ["Photo must be 20 MB or smaller."]
                    });
                }

                var oldFileName = recipe.PhotoFileName;
                recipe.PhotoFileName = await photos.SaveAsync(file, ct);
                recipe.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);

                photos.Delete(oldFileName);

                logger.LogInformation("Photo {FileName} uploaded for recipe {RecipeId} ({Bytes} bytes)", recipe.PhotoFileName, id, file.Length);

                return TypedResults.Ok(RecipeResponse.From(recipe));
            })
            .DisableAntiforgery();

        group.MapDelete("/{id:int}/photo",
            async Task<Results<Ok<RecipeResponse>, NotFound>> (int id, RecipesDb db, PhotoStorage photos,
                CancellationToken ct, ILogger<Program> logger) =>
            {
                var recipe = await db.Recipes.FindAsync(id, ct);
                if (recipe is null)
                {
                    return TypedResults.NotFound();
                }

                var oldFileName = recipe.PhotoFileName;
                recipe.PhotoFileName = null;
                recipe.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();

                photos.Delete(oldFileName);
                return TypedResults.Ok(RecipeResponse.From(recipe));
            });

        // ---------- Import from another website ----------

        // Reads the page's recipe data and returns a draft. Nothing is saved: the user checks it
        // in the form first.
        group.MapPost("/import", async Task<Results<Ok<RecipeDraft>, ValidationProblem, ProblemHttpResult>> (
                ImportRequest input, WebFetcher web, CancellationToken ct, ILogger<Program> logger) =>
            {
                if (WebFetcher.ParseWebUrl(input.Url) is not { } url)
                {
                    return InvalidUrl("Paste a full link, starting with https://.");
                }

                WebContent page;
                try
                {
                    page = await web.GetAsync(url, "text/html,application/xhtml+xml", WebFetcher.MaxPageBytes, ct);
                }
                catch (WebFetchException e)
                {
                    logger.LogInformation("Import of {Url} failed: {Reason}", url, e.Message);
                    return TypedResults.Problem(e.Message, statusCode: StatusCodes.Status502BadGateway,
                        title: "Couldn't load the page");
                }

                var draft = RecipeImporter.Parse(page.Text(), page.Url);
                if (draft is null)
                {
                    return TypedResults.Problem(
                        "This page doesn't include recipe data the app can read. Add the recipe by hand, or plan it as a link.",
                        statusCode: StatusCodes.Status422UnprocessableEntity,
                        title: "No recipe found on that page");
                }

                logger.LogInformation("Imported {Title} from {Url}", draft.Title, page.Url);
                return TypedResults.Ok(draft);
            })
            .ProducesValidationProblem();

        // Downloads a photo from another site (the imported recipe's image) as the recipe's photo.
        group.MapPost("/{id:int}/photo-from-url",
                async Task<Results<Ok<RecipeResponse>, NotFound, ValidationProblem, ProblemHttpResult>> (
                    int id, ImportRequest input, RecipesDb db, PhotoStorage photos, WebFetcher web, CancellationToken ct) =>
                {
                    var recipe = await db.Recipes.FindAsync(id, ct);
                    if (recipe is null)
                    {
                        return TypedResults.NotFound();
                    }
                    if (WebFetcher.ParseWebUrl(input.Url) is not { } url)
                    {
                        return InvalidUrl("That isn't a web address.");
                    }

                    WebContent image;
                    try
                    {
                        image = await web.GetAsync(url, "image/webp,image/jpeg,image/png", PhotoStorage.MaxBytes, ct);
                    }
                    catch (WebFetchException e)
                    {
                        return TypedResults.Problem(e.Message, statusCode: StatusCodes.Status502BadGateway,
                            title: "Couldn't download the photo");
                    }

                    if (image.MediaType is not { } type || !PhotoStorage.IsSupported(type) || image.Body.Length == 0)
                    {
                        return InvalidUrl("The site's photo isn't a JPEG, PNG or WebP image.");
                    }

                    var oldFileName = recipe.PhotoFileName;
                    recipe.PhotoFileName = await photos.SaveAsync(image.Body, type, ct);
                    recipe.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync(ct);
                    photos.Delete(oldFileName);

                    return TypedResults.Ok(RecipeResponse.From(recipe));
                })
            .ProducesValidationProblem();

        group.MapGet("/tags", async (RecipesDb db) =>
        {
            var tagLists = await db.Recipes.Select(r => r.Tags).ToListAsync(); // runs SQL

            var tags = tagLists // in memory from here on
                .SelectMany(t => t)
                .GroupBy(t => t)
                .Select(g => new TagCount(g.Key, g.Count()))
                .OrderBy(x => x.Tag)
                .ToList();


            return TypedResults.Ok(tags);
        });
    }

    // Empty = no source. Otherwise it must be a web link (it's shown as a clickable link).
    static bool TryCleanSourceUrl(string? value, out string? sourceUrl)
    {
        sourceUrl = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        return sourceUrl is null
            || (Uri.TryCreate(sourceUrl, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps));
    }

    static ValidationProblem InvalidSourceUrl() =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]>
        {
            [nameof(RecipeInput.SourceUrl)] = ["Use a full web address starting with http:// or https://."],
        });

    static ValidationProblem InvalidUrl(string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [nameof(ImportRequest.Url)] = [message] });

    static List<string> CleanSteps(List<string>? strings)
    {
        if (strings is null)
        {
            return new List<string>();
        }

        return strings
            .Select(s => s.Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();
    }

    static List<string> CleanTags(List<string>? strings)
    {
        if (strings is null)
        {
            return new List<string>();
        }

        return strings
            .Select(s => s.Trim().ToLowerInvariant())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct()
            .ToList();
    }
}