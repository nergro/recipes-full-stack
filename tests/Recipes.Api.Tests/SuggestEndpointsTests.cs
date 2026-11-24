using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;

namespace Recipes.Api.Tests;

// Suggest picks from every recipe in the database, so each test gets its own empty API.
public class SuggestEndpointsTests
{
    private static readonly DateOnly Start = new(2026, 12, 7);

    private static async Task<RecipesApiFactory> FreshApiAsync()
    {
        var factory = new RecipesApiFactory();
        await factory.InitializeAsync();
        return factory;
    }

    private static async Task<SuggestResponse> SuggestAsync(HttpClient client, int planId)
    {
        var response = await client.PostAsync($"/api/plans/{planId}/suggest", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SuggestResponse>())!;
    }

    private static async Task<PlanResponse> GetPlanAsync(HttpClient client, int planId) =>
        (await client.GetFromJsonAsync<PlanResponse>($"/api/plans/{planId}"))!;

    private static async Task<int[]> CreateRecipesAsync(HttpClient client, params string[] titles)
    {
        var ids = new List<int>();
        foreach (var title in titles)
        {
            ids.Add((await client.CreateRecipeAsync(title)).Id);
        }
        return [.. ids];
    }

    [Fact]
    public async Task Fills_every_dinner_with_leftovers_for_the_next_lunch()
    {
        using var api = await FreshApiAsync();
        var client = api.Client;
        await CreateRecipesAsync(client, "Cepelinai", "Balandėliai", "Guliašas", "Kotletai", "Troškinys");
        var plan = await client.CreatePlanAsync(Start, days: 3);

        var result = await SuggestAsync(client, plan.Id);

        Assert.Equal(new SuggestResponse(3, 0), result);
        var entries = (await GetPlanAsync(client, plan.Id)).Entries;
        Assert.Equal([0, 1, 2], entries.Select(e => e.DayIndex));
        Assert.All(entries, e => Assert.Equal(MealSlot.Dinner, e.Slot));
        Assert.All(entries, e => Assert.True(e.Suggested));
        Assert.Equal(3, entries.Select(e => e.RecipeId).Distinct().Count());
        Assert.Equal([1, 2, null], entries.Select(e => e.LeftoversDayIndex)); // the last day's leftovers would fall outside
        Assert.Equal([4, 4, 2], entries.Select(e => e.Portions));
    }

    [Fact]
    public async Task Leaves_planned_meals_arriving_leftovers_and_noted_dinners_alone()
    {
        using var api = await FreshApiAsync();
        var client = api.Client;
        var ids = await CreateRecipesAsync(client, "Cepelinai", "Balandėliai", "Guliašas", "Kotletai", "Troškinys");
        var plan = await client.CreatePlanAsync(Start, days: 4);
        // Day 0 dinner planned by hand. Day 1 lunch sends leftovers to day 1 dinner. Day 2 dinner has a note.
        await client.AddEntryAsync(plan.Id, new { dayIndex = 0, slot = "Dinner", recipeId = ids[0], portions = 2 });
        await client.AddEntryAsync(plan.Id, new
        {
            dayIndex = 1, slot = "Lunch", title = "Sriuba", portions = 4, leftoversDayIndex = 1, leftoversSlot = "Dinner",
        });
        await client.PutAsJsonAsync($"/api/plans/{plan.Id}/notes", new { dayIndex = 2, slot = "Dinner", text = "Svečiuose" });

        var result = await SuggestAsync(client, plan.Id);

        Assert.Equal(new SuggestResponse(1, 0), result);
        var suggested = Assert.Single((await GetPlanAsync(client, plan.Id)).Entries, e => e.Suggested);
        Assert.Equal(3, suggested.DayIndex);
        Assert.NotEqual(ids[0], suggested.RecipeId); // already in the plan
    }

    [Fact]
    public async Task Leftovers_dont_go_to_a_lunch_that_is_already_planned()
    {
        using var api = await FreshApiAsync();
        var client = api.Client;
        await CreateRecipesAsync(client, "Cepelinai", "Balandėliai");
        var plan = await client.CreatePlanAsync(Start, days: 2);
        await client.AddEntryAsync(plan.Id, new { dayIndex = 1, slot = "Lunch", title = "Darbe", portions = 2 });
        await client.AddEntryAsync(plan.Id, new { dayIndex = 1, slot = "Dinner", title = "Picos", portions = 2 });

        await SuggestAsync(client, plan.Id);

        var suggested = Assert.Single((await GetPlanAsync(client, plan.Id)).Entries, e => e.Suggested);
        Assert.Equal(0, suggested.DayIndex);
        Assert.Null(suggested.LeftoversDayIndex);
        Assert.Equal(2, suggested.Portions);
    }

    [Fact]
    public async Task Suggest_again_replaces_only_meals_that_werent_kept()
    {
        using var api = await FreshApiAsync();
        var client = api.Client;
        await CreateRecipesAsync(client, "Cepelinai", "Balandėliai", "Guliašas", "Kotletai", "Troškinys", "Plovas");
        var plan = await client.CreatePlanAsync(Start, days: 3);
        await SuggestAsync(client, plan.Id);
        var first = (await GetPlanAsync(client, plan.Id)).Entries;
        var kept = first[0];
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/plans/{plan.Id}/entries/{kept.Id}/keep", null)).StatusCode);

        var result = await SuggestAsync(client, plan.Id);

        Assert.Equal(new SuggestResponse(2, 0), result);
        var second = (await GetPlanAsync(client, plan.Id)).Entries;
        Assert.Contains(second, e => e.Id == kept.Id && !e.Suggested);
        // Six recipes: the two replaced ones are used only when nothing else is left, and there is something else.
        var replacedIds = first.Skip(1).Select(e => e.RecipeId).ToHashSet();
        Assert.DoesNotContain(second, e => e.Suggested && replacedIds.Contains(e.RecipeId));
    }

    [Fact]
    public async Task Editing_or_keeping_all_makes_suggestions_permanent()
    {
        using var api = await FreshApiAsync();
        var client = api.Client;
        await CreateRecipesAsync(client, "Cepelinai", "Balandėliai", "Guliašas");
        var plan = await client.CreatePlanAsync(Start, days: 3);
        await SuggestAsync(client, plan.Id);
        var entries = (await GetPlanAsync(client, plan.Id)).Entries;

        var edited = entries[0];
        await client.PutAsJsonAsync($"/api/plans/{plan.Id}/entries/{edited.Id}", new
        {
            dayIndex = edited.DayIndex, slot = "Dinner", recipeId = edited.RecipeId, portions = 6,
            leftoversDayIndex = edited.LeftoversDayIndex, leftoversSlot = edited.LeftoversSlot,
        });
        Assert.False((await GetPlanAsync(client, plan.Id)).Entries.Single(e => e.Id == edited.Id).Suggested);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"/api/plans/{plan.Id}/keep", null)).StatusCode);
        Assert.All((await GetPlanAsync(client, plan.Id)).Entries, e => Assert.False(e.Suggested));
    }

    [Fact]
    public async Task Recipes_cooked_in_the_last_three_weeks_are_suggested_last()
    {
        using var api = await FreshApiAsync();
        var client = api.Client;
        var ids = await CreateRecipesAsync(client, "Cepelinai", "Balandėliai");
        var lastWeek = await client.CreatePlanAsync(Start.AddDays(-7), days: 5);
        await client.AddEntryAsync(lastWeek.Id, new { dayIndex = 4, slot = "Dinner", recipeId = ids[0], portions = 4 });
        var plan = await client.CreatePlanAsync(Start, days: 2);

        var result = await SuggestAsync(client, plan.Id);

        Assert.Equal(new SuggestResponse(2, 0), result);
        var entries = (await GetPlanAsync(client, plan.Id)).Entries;
        Assert.Equal([ids[1], ids[0]], entries.Select(e => e.RecipeId)); // the fresh one first, then the recent one
    }

    [Fact]
    public async Task Reports_dinners_it_had_no_recipe_for()
    {
        using var api = await FreshApiAsync();
        var client = api.Client;
        await CreateRecipesAsync(client, "Cepelinai", "Obuolių pyragas");
        var plan = await client.CreatePlanAsync(Start, days: 3);

        Assert.Equal(new SuggestResponse(1, 2), await SuggestAsync(client, plan.Id));
    }

    [Fact]
    public async Task Reroll_swaps_the_recipe_and_keeps_the_rest()
    {
        using var api = await FreshApiAsync();
        var client = api.Client;
        await CreateRecipesAsync(client, "Cepelinai", "Balandėliai", "Guliašas");
        var plan = await client.CreatePlanAsync(Start, days: 2);
        await SuggestAsync(client, plan.Id);
        var before = (await GetPlanAsync(client, plan.Id)).Entries[0];

        var response = await client.PostAsync($"/api/plans/{plan.Id}/entries/{before.Id}/reroll", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var after = (await response.Content.ReadFromJsonAsync<PlanEntryResponse>())!;
        var entries = (await GetPlanAsync(client, plan.Id)).Entries;
        Assert.NotEqual(before.RecipeId, after.RecipeId);
        Assert.Equal(2, entries.Select(e => e.RecipeId).Distinct().Count()); // not the other day's recipe either
        Assert.Equal((before.DayIndex, before.Portions, before.LeftoversDayIndex), (after.DayIndex, after.Portions, after.LeftoversDayIndex));
        Assert.True(after.Suggested);

        // A 3-day plan uses all three recipes: nothing left to swap to.
        var full = await client.CreatePlanAsync(Start.AddDays(-30), days: 3);
        await SuggestAsync(client, full.Id);
        var fullEntry = (await GetPlanAsync(client, full.Id)).Entries[0];
        var stuck = await client.PostAsync($"/api/plans/{full.Id}/entries/{fullEntry.Id}/reroll", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, stuck.StatusCode);
        Assert.Equal("No other recipe to suggest", (await stuck.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
    }

    [Fact]
    public async Task Missing_plans_and_entries_return_404()
    {
        using var api = await FreshApiAsync();
        var client = api.Client;
        var plan = await client.CreatePlanAsync(Start, days: 2);

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/plans/99999/suggest", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/plans/99999/keep", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/plans/{plan.Id}/entries/99999/keep", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/plans/{plan.Id}/entries/99999/reroll", null)).StatusCode);
    }

    [Fact]
    public async Task Favourite_can_be_set_and_cleared_without_moving_the_recipe()
    {
        using var api = await FreshApiAsync();
        var client = api.Client;
        var recipe = await client.CreateRecipeAsync("Cepelinai");

        var response = await client.PutAsJsonAsync($"/api/recipes/{recipe.Id}/favourite", new { favourite = true });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var starred = (await response.Content.ReadFromJsonAsync<RecipeResponse>())!;
        Assert.True(starred.Favourite);
        Assert.Equal(recipe.UpdatedAt, starred.UpdatedAt);
        Assert.True((await client.GetFromJsonAsync<List<RecipeSummary>>("/api/recipes"))!.Single().Favourite);

        await client.PutAsJsonAsync($"/api/recipes/{recipe.Id}/favourite", new { favourite = false });
        Assert.False((await client.GetFromJsonAsync<RecipeResponse>($"/api/recipes/{recipe.Id}"))!.Favourite);

        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PutAsJsonAsync("/api/recipes/99999/favourite", new { favourite = true })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PutAsJsonAsync($"/api/recipes/{recipe.Id}/favourite", new { })).StatusCode);
    }
}
