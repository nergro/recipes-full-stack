using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;

namespace Recipes.Api.Tests;

public class RecipeIdeasTests
{
    // Cards as lamaistas.lt sends them for "Rodyti daugiau receptų" (trimmed).
    public static string Listing(params (string Slug, string Title)[] recipes) => string.Concat(recipes.Select(r => $"""
                    <div class="cell sDef-4 s1280-4 s1000-3 s760-3 s460-2 s320-2">
            <div class="frame">
                <a href="https://www.lamaistas.lt/receptas/{r.Slug}">
                    <div class="image">
                                            <img loading="lazy" src="https://www.lamaistas.lt/uploads/modules/recipes/thumb300x224/{r.Slug}.jpg"
                                 width="152" height="114"
                                 alt="{r.Title}" title="{r.Title}"/>
                                                    </div>
                    <div class="title">
                        <div class="style">
                            {r.Title}
                        </div>
                    </div>
                </a>
            </div>
        </div>
        """));

    private static readonly Uri Page = new("https://www.lamaistas.lt/receptai/karsti-patiekalai/3");

    [Fact]
    public void Reads_title_link_and_photo_from_each_card()
    {
        var html = Listing(("vistienos-sparneliai-87791", "Vištienos sparneliai su riešutų plutele"),
            ("grikiu-kose-87787", "Kai norisi ir skaniai, ir sočiai: grikių dubenėlis"));

        var ideas = RecipeIdeas.ParseListing(html, Page);

        Assert.Equal(
            [
                new RecipeIdea("Vištienos sparneliai su riešutų plutele", "https://www.lamaistas.lt/receptas/vistienos-sparneliai-87791",
                    "https://www.lamaistas.lt/uploads/modules/recipes/thumb300x224/vistienos-sparneliai-87791.jpg"),
                new RecipeIdea("Kai norisi ir skaniai, ir sočiai: grikių dubenėlis", "https://www.lamaistas.lt/receptas/grikiu-kose-87787",
                    "https://www.lamaistas.lt/uploads/modules/recipes/thumb300x224/grikiu-kose-87787.jpg"),
            ],
            ideas);
    }

    [Fact]
    public void Decodes_entities_resolves_relative_links_and_skips_duplicates_and_other_links()
    {
        const string html = """
            <a href="/straipsnis/kas-naujo-1">Straipsnis</a>
            <a href="/receptas/troskinys-1"><img src="/img/1.jpg" alt="Tro&scaron;kinys &amp; ry&#382;iai"></a>
            <a href="/receptas/troskinys-1"><div class="title"><div class="style">Troškinys</div></div></a>
            <a href="javascript:alert(1)/receptas/x"><img src="/x.jpg" alt="x"></a>
            <a href="/receptas/be-pavadinimo-2"><img src="/img/2.jpg" alt=""></a>
            """;

        var idea = Assert.Single(RecipeIdeas.ParseListing(html, Page));

        Assert.Equal(new RecipeIdea("Troškinys & ryžiai", "https://www.lamaistas.lt/receptas/troskinys-1", "https://www.lamaistas.lt/img/1.jpg"), idea);
    }

    [Fact]
    public void A_page_without_cards_gives_nothing()
    {
        Assert.Empty(RecipeIdeas.ParseListing("<html><body>Puslapis nerastas</body></html>", Page));
    }
}

public class IdeaEndpointsTests(ImportApiFactory factory) : IClassFixture<ImportApiFactory>
{
    private readonly HttpClient _client = factory.Client;

    // Every listing page the endpoint might pick returns these cards.
    private void ServeEveryListing(string html)
    {
        foreach (var (slug, pages) in RecipeIdeas.Categories)
        {
            for (var page = 1; page <= pages; page++)
            {
                factory.Web.AddHtml(RecipeIdeas.PageUrl(slug, page).ToString(), html);
            }
        }
    }

    [Fact]
    public async Task Ideas_skip_imported_recipes_and_desserts_and_put_missing_meats_first()
    {
        ServeEveryListing(RecipeIdeasTests.Listing(
            ("kiaulienos-kepsnys-1", "Kiaulienos kepsnys"),
            ("obuoliu-pyragas-2", "Obuolių pyragas"),
            ("guliasas-3", "Mano guliašas"),
            ("vistienos-troskinys-4", "Vištienos troškinys")));
        await _client.PostAsJsonAsync("/api/recipes", new
        {
            title = "Guliašas", ingredients = new[] { "Mėsa" }, sourceUrl = "http://lamaistas.lt/receptas/guliasas-3/",
        });
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 12, 7), days: 3);
        await _client.AddEntryAsync(plan.Id, new { dayIndex = 0, slot = "Dinner", title = "Kiaulienos šonkauliai", portions = 4 });

        var ideas = await _client.GetFromJsonAsync<List<RecipeIdeaResponse>>($"/api/plans/{plan.Id}/ideas");

        Assert.Equal(["Vištienos troškinys", "Kiaulienos kepsnys"], ideas!.Select(i => i.Title));
        Assert.Equal(["poultry", "pork"], ideas.Select(i => i.Protein));
        Assert.Equal("https://www.lamaistas.lt/uploads/modules/recipes/thumb300x224/vistienos-troskinys-4.jpg", ideas[0].ImageUrl);
    }

    [Fact]
    public async Task Ideas_for_a_missing_plan_return_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/plans/99999/ideas")).StatusCode);
    }

    [Fact]
    public async Task When_the_site_fails_ideas_return_502()
    {
        using var api = new ImportApiFactory(); // nothing registered: every page is a 404
        await api.InitializeAsync();
        var plan = await api.Client.CreatePlanAsync(new DateOnly(2026, 12, 7), days: 3);

        var response = await api.Client.GetAsync($"/api/plans/{plan.Id}/ideas");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal("Couldn't load ideas", (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
    }

    // ---------- Putting a recipe into a dinner ----------

    [Fact]
    public async Task A_free_dinner_gets_the_recipe_with_leftovers_for_the_next_lunch()
    {
        var recipe = await _client.CreateRecipeAsync("Vištienos troškinys");
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 12, 7), days: 3);

        var response = await _client.PostAsJsonAsync($"/api/plans/{plan.Id}/dinners", new { dayIndex = 1, recipeId = recipe.Id });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var entry = (await response.Content.ReadFromJsonAsync<PlanEntryResponse>())!;
        Assert.Equal((1, MealSlot.Dinner, recipe.Id, "Vištienos troškinys"), (entry.DayIndex, entry.Slot, entry.RecipeId, entry.Title));
        Assert.Equal((4, 2, MealSlot.Lunch), (entry.Portions, entry.LeftoversDayIndex, entry.LeftoversSlot));
        Assert.False(entry.Suggested);
    }

    [Fact]
    public async Task It_replaces_a_suggestion_but_not_a_meal_planned_by_hand()
    {
        await _client.CreateRecipeAsync("Cepelinai");
        await _client.CreateRecipeAsync("Balandėliai");
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 12, 7), days: 2);
        await _client.PostAsync($"/api/plans/{plan.Id}/suggest", null);
        var recipe = await _client.CreateRecipeAsync("Naujas receptas"); // after Suggest, so it isn't one of the suggestions
        var suggestions = (await _client.GetFromJsonAsync<PlanResponse>($"/api/plans/{plan.Id}"))!.Entries;
        Assert.All(suggestions, e => Assert.True(e.Suggested));
        await _client.PostAsync($"/api/plans/{plan.Id}/entries/{suggestions[1].Id}/keep", null);

        var replacing = await _client.PostAsJsonAsync($"/api/plans/{plan.Id}/dinners", new { dayIndex = 0, recipeId = recipe.Id });
        var onKept = await _client.PostAsJsonAsync($"/api/plans/{plan.Id}/dinners", new { dayIndex = 1, recipeId = recipe.Id });

        Assert.Equal(HttpStatusCode.Created, replacing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, onKept.StatusCode);
        Assert.Equal("That dinner already has a meal.",
            (await onKept.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors["DayIndex"].Single());
        var entries = (await _client.GetFromJsonAsync<PlanResponse>($"/api/plans/{plan.Id}"))!.Entries;
        Assert.Equal([recipe.Id, suggestions[1].RecipeId], entries.Select(e => e.RecipeId));
    }

    [Fact]
    public async Task A_dinner_with_leftovers_arriving_is_taken_and_bad_input_is_refused()
    {
        var recipe = await _client.CreateRecipeAsync("Dar vienas");
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 12, 7), days: 2);
        await _client.AddEntryAsync(plan.Id, new
        {
            dayIndex = 0, slot = "Lunch", title = "Sriuba", portions = 4, leftoversDayIndex = 0, leftoversSlot = "Dinner",
        });

        var taken = await _client.PostAsJsonAsync($"/api/plans/{plan.Id}/dinners", new { dayIndex = 0, recipeId = recipe.Id });
        var outside = await _client.PostAsJsonAsync($"/api/plans/{plan.Id}/dinners", new { dayIndex = 5, recipeId = recipe.Id });
        var noRecipe = await _client.PostAsJsonAsync($"/api/plans/{plan.Id}/dinners", new { dayIndex = 1, recipeId = 99999 });
        var noPlan = await _client.PostAsJsonAsync("/api/plans/99999/dinners", new { dayIndex = 1, recipeId = recipe.Id });

        Assert.Equal(HttpStatusCode.BadRequest, taken.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, outside.StatusCode);
        Assert.Contains("RecipeId", (await noRecipe.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors.Keys);
        Assert.Equal(HttpStatusCode.NotFound, noPlan.StatusCode);
    }
}
