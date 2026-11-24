using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;

namespace Recipes.Api.Tests;

public class PlanEndpointsTests(RecipesApiFactory factory) : IClassFixture<RecipesApiFactory>
{
    private readonly HttpClient _client = factory.Client;

    [Fact]
    public async Task Create_then_get_returns_an_empty_plan()
    {
        var created = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25), days: 7);

        var plan = await _client.GetFromJsonAsync<PlanResponse>($"/api/plans/{created.Id}");

        Assert.NotNull(plan);
        Assert.Equal(new DateOnly(2026, 11, 25), plan.StartDate);
        Assert.Equal(7, plan.Days);
        Assert.Empty(plan.Entries);
    }

    [Fact]
    public async Task Start_date_is_sent_as_a_plain_date()
    {
        var created = await _client.CreatePlanAsync(new DateOnly(2026, 12, 1));

        var json = await _client.GetStringAsync($"/api/plans/{created.Id}");

        Assert.Contains("\"startDate\":\"2026-12-01\"", json);
    }

    [Theory]
    [InlineData("""{ "days": 7 }""", "StartDate")]
    [InlineData("""{ "startDate": "2026-11-25", "days": 0 }""", "Days")]
    [InlineData("""{ "startDate": "2026-11-25", "days": 15 }""", "Days")]
    public async Task Invalid_plan_returns_400_with_the_field_name(string json, string expectedErrorField)
    {
        var response = await _client.PostAsync("/api/plans", Json(json));

        await AssertValidationError(response, expectedErrorField);
    }

    [Fact]
    public async Task Recipe_entry_takes_title_photo_and_servings_from_the_recipe()
    {
        var recipe = await _client.CreateRecipeAsync("Suktinukai su vištiena", servings: 4);
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25));

        var entry = await _client.AddEntryAsync(plan.Id, new { dayIndex = 0, slot = "Dinner", recipeId = recipe.Id, portions = 4, leftoversDayIndex = 1, leftoversSlot = "Lunch" });

        Assert.Equal(recipe.Id, entry.RecipeId);
        Assert.Equal("Suktinukai su vištiena", entry.Title);
        Assert.Equal(4, entry.RecipeServings);
        Assert.Equal(MealSlot.Dinner, entry.Slot);
        Assert.Equal(1, entry.LeftoversDayIndex);
        Assert.Equal(MealSlot.Lunch, entry.LeftoversSlot);
        Assert.Null(entry.Url);
    }

    [Fact]
    public async Task External_and_text_entries_need_only_a_title()
    {
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25));

        var link = await _client.AddEntryAsync(plan.Id, new
        {
            dayIndex = 1, slot = "Dinner", title = "  Gaivios salotos ", url = "https://www.lamaistas.lt/receptas/x-81194", portions = 4, leftoversDayIndex = 2, leftoversSlot = "Lunch",
        });
        var text = await _client.AddEntryAsync(plan.Id, new { dayIndex = 3, slot = "Dinner", title = "Šaltekai", portions = 2 });

        Assert.Null(link.RecipeId);
        Assert.Equal("Gaivios salotos", link.Title);
        Assert.Equal("https://www.lamaistas.lt/receptas/x-81194", link.Url);
        Assert.Equal("Šaltekai", text.Title);
        Assert.Null(text.Url);
        Assert.Null(text.LeftoversDayIndex);
        Assert.Null(text.LeftoversSlot);
    }

    [Fact]
    public async Task Leftovers_can_go_to_any_later_meal()
    {
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25));

        var sameDay = await _client.AddEntryAsync(plan.Id, new { dayIndex = 0, slot = "Lunch", title = "Sriuba", portions = 4, leftoversDayIndex = 0, leftoversSlot = "Dinner" });
        var later = await _client.AddEntryAsync(plan.Id, new { dayIndex = 1, slot = "Dinner", title = "Guliašas", portions = 4, leftoversDayIndex = 4, leftoversSlot = "Lunch" });

        Assert.Equal((0, MealSlot.Dinner), (sameDay.LeftoversDayIndex, sameDay.LeftoversSlot));
        Assert.Equal((4, MealSlot.Lunch), (later.LeftoversDayIndex, later.LeftoversSlot));
    }

    [Theory]
    [InlineData(1, "Dinner", 1, "Dinner")] // the same meal
    [InlineData(1, "Dinner", 1, "Lunch")]  // earlier that day
    [InlineData(1, "Dinner", 0, "Dinner")] // an earlier day
    [InlineData(1, "Dinner", 3, "Lunch")]  // past the end (plan has 3 days)
    [InlineData(1, "Dinner", 2, null)]     // day without a meal
    [InlineData(1, "Dinner", null, "Lunch")]
    public async Task Leftovers_must_be_a_later_meal_in_the_plan(int dayIndex, string slot, int? leftoversDayIndex, string? leftoversSlot)
    {
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25), days: 3);

        var response = await _client.PostAsJsonAsync($"/api/plans/{plan.Id}/entries",
            new { dayIndex, slot, title = "x", portions = 4, leftoversDayIndex, leftoversSlot });

        await AssertValidationError(response, "LeftoversDayIndex");
    }

    [Theory]
    [InlineData("""{ "dayIndex": 0, "slot": "Dinner", "portions": 4 }""", "Title")]
    [InlineData("""{ "dayIndex": 0, "slot": "Dinner", "title": "   ", "portions": 4 }""", "Title")]
    [InlineData("""{ "dayIndex": 0, "title": "x", "portions": 4 }""", "Slot")]
    [InlineData("""{ "dayIndex": 0, "slot": "Dinner", "title": "x", "portions": 0 }""", "Portions")]
    [InlineData("""{ "dayIndex": 3, "slot": "Dinner", "title": "x", "portions": 4 }""", "DayIndex")] // plan has 3 days
    [InlineData("""{ "dayIndex": 0, "slot": "Dinner", "title": "x", "url": "lamaistas.lt", "portions": 4 }""", "Url")]
    [InlineData("""{ "dayIndex": 0, "slot": "Dinner", "title": "x", "url": "javascript:alert(1)", "portions": 4 }""", "Url")]
    [InlineData("""{ "dayIndex": 0, "slot": "Dinner", "recipeId": 999999, "portions": 4 }""", "RecipeId")]
    public async Task Invalid_entry_returns_400_with_the_field_name(string json, string expectedErrorField)
    {
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25), days: 3);

        var response = await _client.PostAsync($"/api/plans/{plan.Id}/entries", Json(json));

        await AssertValidationError(response, expectedErrorField);
    }

    [Fact]
    public async Task Entries_are_sorted_by_day_then_lunch_before_dinner()
    {
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25));
        await _client.AddEntryAsync(plan.Id, new { dayIndex = 2, slot = "Dinner", title = "C", portions = 4 });
        await _client.AddEntryAsync(plan.Id, new { dayIndex = 0, slot = "Dinner", title = "B", portions = 4 });
        await _client.AddEntryAsync(plan.Id, new { dayIndex = 0, slot = "Lunch", title = "A", portions = 2 });

        var loaded = await _client.GetFromJsonAsync<PlanResponse>($"/api/plans/{plan.Id}");

        Assert.Equal(["A", "B", "C"], loaded!.Entries.Select(e => e.Title));
    }

    [Fact]
    public async Task Put_entry_can_switch_from_recipe_to_text_and_move_day()
    {
        var recipe = await _client.CreateRecipeAsync("Guliašas");
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25));
        var entry = await _client.AddEntryAsync(plan.Id, new { dayIndex = 0, slot = "Dinner", recipeId = recipe.Id, portions = 4 });

        var response = await _client.PutAsJsonAsync($"/api/plans/{plan.Id}/entries/{entry.Id}",
            new { dayIndex = 4, slot = "Dinner", title = "Picos", portions = 2 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<PlanEntryResponse>();
        Assert.Null(updated!.RecipeId);
        Assert.Equal("Picos", updated.Title);
        Assert.Equal(4, updated.DayIndex);
        Assert.Equal(2, updated.Portions);
    }

    [Fact]
    public async Task Entry_of_another_plan_returns_404()
    {
        var planA = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25));
        var planB = await _client.CreatePlanAsync(new DateOnly(2026, 12, 2));
        var entry = await _client.AddEntryAsync(planA.Id, new { dayIndex = 0, slot = "Dinner", title = "x", portions = 4 });

        var put = await _client.PutAsJsonAsync($"/api/plans/{planB.Id}/entries/{entry.Id}", new { dayIndex = 0, slot = "Dinner", title = "y", portions = 4 });
        var delete = await _client.DeleteAsync($"/api/plans/{planB.Id}/entries/{entry.Id}");

        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
    }

    [Fact]
    public async Task Delete_entry_removes_it()
    {
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25));
        var entry = await _client.AddEntryAsync(plan.Id, new { dayIndex = 0, slot = "Dinner", title = "x", portions = 4 });

        var response = await _client.DeleteAsync($"/api/plans/{plan.Id}/entries/{entry.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var loaded = await _client.GetFromJsonAsync<PlanResponse>($"/api/plans/{plan.Id}");
        Assert.Empty(loaded!.Entries);
    }

    [Fact]
    public async Task Deleting_a_recipe_keeps_the_entry_with_its_title()
    {
        var recipe = await _client.CreateRecipeAsync("Cepelinai");
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25));
        await _client.AddEntryAsync(plan.Id, new { dayIndex = 0, slot = "Dinner", recipeId = recipe.Id, portions = 4 });

        await _client.DeleteAsync($"/api/recipes/{recipe.Id}");

        var loaded = await _client.GetFromJsonAsync<PlanResponse>($"/api/plans/{plan.Id}");
        var entry = Assert.Single(loaded!.Entries);
        Assert.Null(entry.RecipeId);
        Assert.Equal("Cepelinai", entry.Title);
    }

    [Fact]
    public async Task Renaming_a_recipe_shows_the_new_title_in_the_plan()
    {
        var recipe = await _client.CreateRecipeAsync("Blynai");
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25));
        await _client.AddEntryAsync(plan.Id, new { dayIndex = 0, slot = "Dinner", recipeId = recipe.Id, portions = 4 });

        await _client.PutAsJsonAsync($"/api/recipes/{recipe.Id}", new { title = "Varškės blynai", ingredients = new[] { "Varškė" } });

        var loaded = await _client.GetFromJsonAsync<PlanResponse>($"/api/plans/{plan.Id}");
        Assert.Equal("Varškės blynai", Assert.Single(loaded!.Entries).Title);
    }

    [Fact]
    public async Task Put_plan_moves_start_date_and_keeps_entries()
    {
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25));
        await _client.AddEntryAsync(plan.Id, new { dayIndex = 2, slot = "Dinner", title = "x", portions = 4 });

        var response = await _client.PutAsJsonAsync($"/api/plans/{plan.Id}", new { startDate = "2026-11-27", days = 5 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.Content.ReadFromJsonAsync<PlanResponse>();
        Assert.Equal(new DateOnly(2026, 11, 27), updated!.StartDate);
        Assert.Equal(2, Assert.Single(updated.Entries).DayIndex);
    }

    [Fact]
    public async Task Put_plan_refuses_to_cut_off_planned_days()
    {
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25), days: 7);
        await _client.AddEntryAsync(plan.Id, new { dayIndex = 5, slot = "Dinner", title = "x", portions = 4 });

        var response = await _client.PutAsJsonAsync($"/api/plans/{plan.Id}", new { startDate = "2026-11-25", days = 5 });

        await AssertValidationError(response, "Days");
    }

    [Fact]
    public async Task Put_plan_refuses_to_cut_off_planned_leftovers()
    {
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25), days: 7);
        await _client.AddEntryAsync(plan.Id, new { dayIndex = 1, slot = "Dinner", title = "x", portions = 4, leftoversDayIndex = 5, leftoversSlot = "Lunch" });

        var response = await _client.PutAsJsonAsync($"/api/plans/{plan.Id}", new { startDate = "2026-11-25", days = 5 });

        await AssertValidationError(response, "Days");
    }

    [Fact]
    public async Task Delete_plan_removes_it_and_its_entries()
    {
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25));
        var entry = await _client.AddEntryAsync(plan.Id, new { dayIndex = 0, slot = "Dinner", title = "x", portions = 4 });

        var response = await _client.DeleteAsync($"/api/plans/{plan.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/plans/{plan.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync($"/api/plans/{plan.Id}/entries/{entry.Id}")).StatusCode);
    }

    [Fact]
    public async Task List_returns_newest_start_date_first_with_entry_counts()
    {
        var older = await _client.CreatePlanAsync(new DateOnly(2030, 1, 1));
        var newer = await _client.CreatePlanAsync(new DateOnly(2030, 1, 8));
        await _client.AddEntryAsync(newer.Id, new { dayIndex = 0, slot = "Dinner", title = "x", portions = 4 });

        var plans = await _client.GetFromJsonAsync<List<PlanSummary>>("/api/plans");

        var ids = plans!.Select(p => p.Id).ToList();
        Assert.True(ids.IndexOf(newer.Id) < ids.IndexOf(older.Id));
        Assert.Equal(1, plans.Single(p => p.Id == newer.Id).EntryCount);
    }

    [Fact]
    public async Task List_includes_meal_titles_in_plan_order_without_repeats()
    {
        var recipe = await _client.CreateRecipeAsync("Šonkauliai");
        var plan = await _client.CreatePlanAsync(new DateOnly(2031, 1, 1));
        await _client.AddEntryAsync(plan.Id, new { dayIndex = 3, slot = "Dinner", title = "Šaltekai", portions = 4 });
        await _client.AddEntryAsync(plan.Id, new { dayIndex = 0, slot = "Dinner", recipeId = recipe.Id, portions = 4 });
        await _client.AddEntryAsync(plan.Id, new { dayIndex = 0, slot = "Lunch", title = "Sriuba", portions = 2 });
        await _client.AddEntryAsync(plan.Id, new { dayIndex = 5, slot = "Dinner", recipeId = recipe.Id, portions = 4 });

        var plans = await _client.GetFromJsonAsync<List<PlanSummary>>("/api/plans");

        var summary = plans!.Single(p => p.Id == plan.Id);
        Assert.Equal(["Sriuba", "Šonkauliai", "Šaltekai"], summary.Meals);
        Assert.Equal(4, summary.EntryCount);
    }

    [Fact]
    public async Task Missing_plan_returns_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/plans/999999")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync("/api/plans/999999")).StatusCode);
        var addEntry = await _client.PostAsJsonAsync("/api/plans/999999/entries", new { dayIndex = 0, slot = "Dinner", title = "x", portions = 4 });
        Assert.Equal(HttpStatusCode.NotFound, addEntry.StatusCode);
    }

    // ---------- Copying a plan ----------

    [Fact]
    public async Task New_plan_can_copy_meals_leftovers_and_notes_from_another_plan()
    {
        var recipe = await _client.CreateRecipeAsync("Guliašas", servings: 4);
        var source = await _client.CreatePlanAsync(new DateOnly(2026, 11, 18));
        await _client.AddEntryAsync(source.Id, new { dayIndex = 0, slot = "Dinner", recipeId = recipe.Id, portions = 4, leftoversDayIndex = 2, leftoversSlot = "Lunch" });
        await _client.AddEntryAsync(source.Id, new { dayIndex = 3, slot = "Dinner", title = "Salotos", url = "https://www.lamaistas.lt/receptas/x", portions = 2 });
        await _client.PutAsJsonAsync($"/api/plans/{source.Id}/notes", new { dayIndex = 1, slot = "Lunch", text = "Eating alone" });

        var response = await _client.PostAsJsonAsync("/api/plans", new { startDate = "2026-11-25", days = 7, copyFromPlanId = source.Id });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var copy = await response.Content.ReadFromJsonAsync<PlanResponse>();
        Assert.Equal(new DateOnly(2026, 11, 25), copy!.StartDate);
        Assert.Collection(copy.Entries,
            e =>
            {
                Assert.Equal((0, MealSlot.Dinner, recipe.Id, "Guliašas", 4), (e.DayIndex, e.Slot, e.RecipeId!.Value, e.Title, e.Portions));
                Assert.Equal((2, MealSlot.Lunch), (e.LeftoversDayIndex!.Value, e.LeftoversSlot!.Value));
                Assert.Equal(4, e.RecipeServings); // recipe loaded, not just the copied title
            },
            e => Assert.Equal((3, "Salotos", "https://www.lamaistas.lt/receptas/x", 2), (e.DayIndex, e.Title, e.Url, e.Portions)));
        Assert.Equal("Eating alone", Assert.Single(copy.Notes).Text);
    }

    [Fact]
    public async Task Copy_into_a_shorter_plan_leaves_out_what_does_not_fit()
    {
        var source = await _client.CreatePlanAsync(new DateOnly(2026, 11, 18), days: 7);
        await _client.AddEntryAsync(source.Id, new { dayIndex = 1, slot = "Dinner", title = "Fits, leftovers don't", portions = 4, leftoversDayIndex = 5, leftoversSlot = "Lunch" });
        await _client.AddEntryAsync(source.Id, new { dayIndex = 5, slot = "Dinner", title = "Too late", portions = 4 });
        await _client.PutAsJsonAsync($"/api/plans/{source.Id}/notes", new { dayIndex = 6, slot = "Lunch", text = "Too late" });

        var response = await _client.PostAsJsonAsync("/api/plans", new { startDate = "2026-11-25", days = 3, copyFromPlanId = source.Id });

        var copy = await response.Content.ReadFromJsonAsync<PlanResponse>();
        var entry = Assert.Single(copy!.Entries);
        Assert.Equal("Fits, leftovers don't", entry.Title);
        Assert.Null(entry.LeftoversDayIndex);
        Assert.Null(entry.LeftoversSlot);
        Assert.Empty(copy.Notes);
    }

    [Fact]
    public async Task Copy_is_independent_of_the_source_plan()
    {
        var source = await _client.CreatePlanAsync(new DateOnly(2026, 11, 18));
        var entry = await _client.AddEntryAsync(source.Id, new { dayIndex = 0, slot = "Dinner", title = "Blynai", portions = 4 });
        var response = await _client.PostAsJsonAsync("/api/plans", new { startDate = "2026-11-25", days = 7, copyFromPlanId = source.Id });
        var copy = await response.Content.ReadFromJsonAsync<PlanResponse>();

        await _client.DeleteAsync($"/api/plans/{source.Id}");

        var loaded = await _client.GetFromJsonAsync<PlanResponse>($"/api/plans/{copy!.Id}");
        var copied = Assert.Single(loaded!.Entries);
        Assert.Equal("Blynai", copied.Title);
        Assert.NotEqual(entry.Id, copied.Id);
    }

    [Fact]
    public async Task Copy_from_a_missing_plan_returns_400()
    {
        var response = await _client.PostAsJsonAsync("/api/plans", new { startDate = "2026-11-25", days = 7, copyFromPlanId = 999999 });

        await AssertValidationError(response, "CopyFromPlanId");
    }

    // ---------- Notes ----------

    [Fact]
    public async Task Note_is_saved_trimmed_and_returned_with_the_plan()
    {
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25));

        var response = await _client.PutAsJsonAsync($"/api/plans/{plan.Id}/notes", new { dayIndex = 1, slot = "Lunch", text = "  Eating alone " });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var loaded = await _client.GetFromJsonAsync<PlanResponse>($"/api/plans/{plan.Id}");
        var note = Assert.Single(loaded!.Notes);
        Assert.Equal((1, MealSlot.Lunch, "Eating alone"), (note.DayIndex, note.Slot, note.Text));
    }

    [Fact]
    public async Task Saving_a_note_again_replaces_it_and_empty_text_removes_it()
    {
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25));
        await _client.PutAsJsonAsync($"/api/plans/{plan.Id}/notes", new { dayIndex = 2, slot = "Dinner", text = "Busy" });
        await _client.PutAsJsonAsync($"/api/plans/{plan.Id}/notes", new { dayIndex = 2, slot = "Lunch", text = "Other slot" });

        await _client.PutAsJsonAsync($"/api/plans/{plan.Id}/notes", new { dayIndex = 2, slot = "Dinner", text = "Busy, cook something quick" });
        var replaced = await _client.GetFromJsonAsync<PlanResponse>($"/api/plans/{plan.Id}");
        var removeResponse = await _client.PutAsJsonAsync($"/api/plans/{plan.Id}/notes", new { dayIndex = 2, slot = "Dinner", text = "  " });
        var removed = await _client.GetFromJsonAsync<PlanResponse>($"/api/plans/{plan.Id}");

        Assert.Equal(["Other slot", "Busy, cook something quick"], replaced!.Notes.Select(n => n.Text));
        Assert.Equal(HttpStatusCode.NoContent, removeResponse.StatusCode);
        Assert.Equal("Other slot", Assert.Single(removed!.Notes).Text);
    }

    [Theory]
    [InlineData("""{ "dayIndex": 3, "slot": "Lunch", "text": "x" }""", "DayIndex")] // plan has 3 days
    [InlineData("""{ "dayIndex": 0, "text": "x" }""", "Slot")]
    public async Task Invalid_note_returns_400_with_the_field_name(string json, string expectedErrorField)
    {
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25), days: 3);

        var response = await _client.PutAsync($"/api/plans/{plan.Id}/notes", Json(json));

        await AssertValidationError(response, expectedErrorField);
    }

    [Fact]
    public async Task Too_long_note_returns_400()
    {
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25));

        var response = await _client.PutAsJsonAsync($"/api/plans/{plan.Id}/notes", new { dayIndex = 0, slot = "Lunch", text = new string('x', 501) });

        await AssertValidationError(response, "Text");
    }

    [Fact]
    public async Task Put_plan_refuses_to_cut_off_notes()
    {
        var plan = await _client.CreatePlanAsync(new DateOnly(2026, 11, 25), days: 7);
        await _client.PutAsJsonAsync($"/api/plans/{plan.Id}/notes", new { dayIndex = 6, slot = "Lunch", text = "Away" });

        var response = await _client.PutAsJsonAsync($"/api/plans/{plan.Id}", new { startDate = "2026-11-25", days = 5 });

        await AssertValidationError(response, "Days");
    }

    [Fact]
    public async Task Note_on_missing_plan_returns_404()
    {
        var response = await _client.PutAsJsonAsync("/api/plans/999999/notes", new { dayIndex = 0, slot = "Lunch", text = "x" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static StringContent Json(string json) => new(json, System.Text.Encoding.UTF8, "application/json");

    private static async Task AssertValidationError(HttpResponseMessage response, string expectedErrorField)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Contains(expectedErrorField, problem!.Errors.Keys);
    }
}
