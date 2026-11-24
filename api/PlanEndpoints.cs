using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Recipes.Api;

public static class PlanEndpoints
{
    public static void MapPlanEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/plans");

        group.MapGet("/", async (RecipesDb db) =>
        {
            var plans = await db.MealPlans
                .AsNoTracking()
                .OrderByDescending(p => p.StartDate)
                .ThenByDescending(p => p.Id)
                .Select(p => new
                {
                    p.Id,
                    p.StartDate,
                    p.Days,
                    Titles = p.Entries
                        .OrderBy(e => e.DayIndex)
                        .ThenBy(e => e.Slot == MealSlot.Lunch ? 0 : 1) // Slot is stored as text: "Dinner" < "Lunch"
                        .ThenBy(e => e.Id)
                        .Select(e => e.Recipe != null ? e.Recipe.Title : e.Title)
                        .ToList(),
                })
                .ToListAsync(); // runs SQL

            return TypedResults.Ok(plans // in memory from here on
                .Select(p => new PlanSummary(p.Id, p.StartDate, p.Days, p.Titles.Count, p.Titles.Distinct().ToList()))
                .ToList());
        });

        group.MapGet("/{id:int}", async Task<Results<Ok<PlanResponse>, NotFound>> (int id, RecipesDb db) =>
        {
            var plan = await LoadPlan(db, id);
            return plan is null ? TypedResults.NotFound() : TypedResults.Ok(PlanResponse.From(plan));
        });

        group.MapPost("/", async Task<Results<Created<PlanResponse>, ValidationProblem>> (NewPlanInput input, RecipesDb db) =>
            {
                MealPlan? source = null;
                if (input.CopyFromPlanId is int sourceId)
                {
                    source = await db.MealPlans
                        .AsNoTracking()
                        .Include(p => p.Entries)
                        .ThenInclude(e => e.Recipe)
                        .Include(p => p.Notes)
                        .AsSplitQuery()
                        .FirstOrDefaultAsync(p => p.Id == sourceId);
                    if (source is null)
                    {
                        return Invalid(nameof(NewPlanInput.CopyFromPlanId), "That plan doesn't exist (any more).");
                    }
                }

                var now = DateTime.UtcNow;
                var plan = new MealPlan
                {
                    StartDate = input.StartDate!.Value, // [Required] already rejected null
                    Days = input.Days,
                    CreatedAt = now,
                    UpdatedAt = now,
                };
                if (source is not null)
                {
                    CopyMeals(source, plan);
                }

                db.MealPlans.Add(plan);
                await db.SaveChangesAsync();

                var created = await LoadPlan(db, plan.Id); // with recipes, for current titles and photos
                return TypedResults.Created($"/api/plans/{plan.Id}", PlanResponse.From(created!));
            })
            .ProducesValidationProblem();

        // Entries belong to a day number, not a date, so moving the start date moves the whole plan.
        group.MapPut("/{id:int}",
                async Task<Results<Ok<PlanResponse>, NotFound, ValidationProblem>> (int id, PlanInput input, RecipesDb db) =>
                {
                    var plan = await LoadPlan(db, id);
                    if (plan is null)
                    {
                        return TypedResults.NotFound();
                    }

                    var lastUsedDay = plan.Entries
                        .Select(e => Math.Max(e.DayIndex, e.LeftoversDayIndex ?? -1))
                        .Concat(plan.Notes.Select(n => n.DayIndex))
                        .DefaultIfEmpty(-1)
                        .Max();
                    if (lastUsedDay >= input.Days)
                    {
                        return Invalid(nameof(PlanInput.Days),
                            $"Day {lastUsedDay + 1} has meals or notes planned. Move or remove them first.");
                    }

                    plan.StartDate = input.StartDate!.Value;
                    plan.Days = input.Days;
                    plan.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync();

                    return TypedResults.Ok(PlanResponse.From(plan));
                })
            .ProducesValidationProblem();

        group.MapDelete("/{id:int}", async Task<Results<NoContent, NotFound>> (int id, RecipesDb db) =>
        {
            var deleted = await db.MealPlans.Where(p => p.Id == id).ExecuteDeleteAsync(); // entries cascade
            return deleted == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
        });

        // ---------- Entries ----------

        group.MapPost("/{id:int}/entries",
                async Task<Results<Created<PlanEntryResponse>, NotFound, ValidationProblem>> (
                    int id, PlanEntryInput input, RecipesDb db) =>
                {
                    var plan = await db.MealPlans.FindAsync(id);
                    if (plan is null)
                    {
                        return TypedResults.NotFound();
                    }

                    var entry = new PlanEntry { Title = "" };
                    var error = await Apply(input, plan, entry, db);
                    if (error is not null)
                    {
                        return error;
                    }

                    plan.Entries.Add(entry);
                    plan.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync();

                    return TypedResults.Created($"/api/plans/{id}/entries/{entry.Id}", PlanEntryResponse.From(entry));
                })
            .ProducesValidationProblem();

        group.MapPut("/{id:int}/entries/{entryId:int}",
                async Task<Results<Ok<PlanEntryResponse>, NotFound, ValidationProblem>> (
                    int id, int entryId, PlanEntryInput input, RecipesDb db) =>
                {
                    var entry = await db.PlanEntries
                        .Include(e => e.MealPlan)
                        .FirstOrDefaultAsync(e => e.Id == entryId && e.MealPlanId == id);
                    if (entry is null)
                    {
                        return TypedResults.NotFound();
                    }

                    var error = await Apply(input, entry.MealPlan, entry, db);
                    if (error is not null)
                    {
                        return error;
                    }

                    entry.MealPlan.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync();

                    return TypedResults.Ok(PlanEntryResponse.From(entry));
                })
            .ProducesValidationProblem();

        group.MapDelete("/{id:int}/entries/{entryId:int}",
            async Task<Results<NoContent, NotFound>> (int id, int entryId, RecipesDb db) =>
            {
                var entry = await db.PlanEntries
                    .Include(e => e.MealPlan)
                    .FirstOrDefaultAsync(e => e.Id == entryId && e.MealPlanId == id);
                if (entry is null)
                {
                    return TypedResults.NotFound();
                }

                db.PlanEntries.Remove(entry);
                entry.MealPlan.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();

                return TypedResults.NoContent();
            });

        MapNoteEndpoints(group);
    }

    // Copies meals and notes onto the same day numbers. A shorter new plan leaves out the days
    // that don't fit, and leftovers that would land after its end.
    static void CopyMeals(MealPlan source, MealPlan target)
    {
        foreach (var e in source.Entries.Where(e => e.DayIndex < target.Days))
        {
            var leftoversFit = e.LeftoversDayIndex < target.Days;
            target.Entries.Add(new PlanEntry
            {
                DayIndex = e.DayIndex,
                Slot = e.Slot,
                RecipeId = e.RecipeId,
                Title = e.Recipe?.Title ?? e.Title,
                Url = e.Url,
                Portions = e.Portions,
                LeftoversDayIndex = leftoversFit ? e.LeftoversDayIndex : null,
                LeftoversSlot = leftoversFit ? e.LeftoversSlot : null,
            });
        }

        foreach (var n in source.Notes.Where(n => n.DayIndex < target.Days))
        {
            target.Notes.Add(new PlanNote { DayIndex = n.DayIndex, Slot = n.Slot, Text = n.Text });
        }
    }

    static Task<MealPlan?> LoadPlan(RecipesDb db, int id) =>
        db.MealPlans
            .Include(p => p.Entries)
            .ThenInclude(e => e.Recipe)
            .Include(p => p.Notes)
            .AsSplitQuery() // two collections: one query each instead of a multiplied JOIN
            .FirstOrDefaultAsync(p => p.Id == id);

    // Checks the rules the attributes on PlanEntryInput can't express, then copies the input
    // onto the entry. Returns a validation problem, or null when everything was fine.
    // ---------- Notes ----------

    static void MapNoteEndpoints(RouteGroupBuilder group)
    {
        // Sets the note on one slot (creates or replaces it). Empty text removes it.
        group.MapPut("/{id:int}/notes",
                async Task<Results<Ok<PlanNoteResponse>, NoContent, NotFound, ValidationProblem>> (
                    int id, PlanNoteInput input, RecipesDb db) =>
                {
                    var plan = await db.MealPlans.Include(p => p.Notes).FirstOrDefaultAsync(p => p.Id == id);
                    if (plan is null)
                    {
                        return TypedResults.NotFound();
                    }
                    if (input.DayIndex >= plan.Days)
                    {
                        return Invalid(nameof(PlanNoteInput.DayIndex), $"The plan has {plan.Days} days.");
                    }

                    var slot = input.Slot!.Value; // [Required] already rejected null
                    var text = input.Text?.Trim() ?? "";
                    var note = plan.Notes.FirstOrDefault(n => n.DayIndex == input.DayIndex && n.Slot == slot);
                    plan.UpdatedAt = DateTime.UtcNow;

                    if (text == "")
                    {
                        if (note is not null)
                        {
                            plan.Notes.Remove(note);
                            db.PlanNotes.Remove(note);
                        }
                        await db.SaveChangesAsync();
                        return TypedResults.NoContent();
                    }

                    if (note is null)
                    {
                        note = new PlanNote { DayIndex = input.DayIndex, Slot = slot, Text = text };
                        plan.Notes.Add(note);
                    }
                    else
                    {
                        note.Text = text;
                    }
                    await db.SaveChangesAsync();

                    return TypedResults.Ok(PlanNoteResponse.From(note));
                })
            .ProducesValidationProblem();
    }

    static async Task<ValidationProblem?> Apply(PlanEntryInput input, MealPlan plan, PlanEntry entry, RecipesDb db)
    {
        if (input.DayIndex >= plan.Days)
        {
            return Invalid(nameof(PlanEntryInput.DayIndex), $"The plan has {plan.Days} days.");
        }

        var title = string.IsNullOrWhiteSpace(input.Title) ? null : input.Title.Trim();
        var url = string.IsNullOrWhiteSpace(input.Url) ? null : input.Url.Trim();

        if (url is not null && !IsWebLink(url))
        {
            return Invalid(nameof(PlanEntryInput.Url), "Use a full web address starting with http:// or https://.");
        }

        Recipe? recipe = null;
        if (input.RecipeId is int recipeId)
        {
            recipe = await db.Recipes.FindAsync(recipeId);
            if (recipe is null)
            {
                return Invalid(nameof(PlanEntryInput.RecipeId), "That recipe doesn't exist (any more).");
            }
        }
        else if (title is null)
        {
            return Invalid(nameof(PlanEntryInput.Title), "Pick a recipe or type what you'll eat.");
        }

        var slot = input.Slot!.Value; // [Required] already rejected null

        if (input.LeftoversDayIndex.HasValue != input.LeftoversSlot.HasValue)
        {
            return Invalid(nameof(PlanEntryInput.LeftoversDayIndex), "Leftovers need both a day and a meal.");
        }
        if (input.LeftoversDayIndex is int leftoversDay && input.LeftoversSlot is MealSlot leftoversSlot)
        {
            if (leftoversDay >= plan.Days)
            {
                return Invalid(nameof(PlanEntryInput.LeftoversDayIndex), $"The plan has {plan.Days} days.");
            }
            if (MealOrder(leftoversDay, leftoversSlot) <= MealOrder(input.DayIndex, slot))
            {
                return Invalid(nameof(PlanEntryInput.LeftoversDayIndex), "Leftovers must be eaten at a later meal.");
            }
        }

        entry.DayIndex = input.DayIndex;
        entry.Slot = slot;
        entry.Recipe = recipe;
        entry.RecipeId = recipe?.Id;
        entry.Title = recipe?.Title ?? title!;
        entry.Url = recipe is null ? url : null;
        entry.Portions = input.Portions;
        entry.LeftoversDayIndex = input.LeftoversDayIndex;
        entry.LeftoversSlot = input.LeftoversSlot;
        return null;
    }

    // Meals in time order: day 0 lunch = 0, day 0 dinner = 1, day 1 lunch = 2, ...
    static int MealOrder(int dayIndex, MealSlot slot) => dayIndex * 2 + (int)slot;

    static bool IsWebLink(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
