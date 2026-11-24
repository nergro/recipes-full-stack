using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Recipes.Api;

public static class PlanEndpoints
{
    // One portion = one person, one meal. Same as PEOPLE in web/src/plan.ts.
    const int People = 2;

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
        MapSuggestEndpoints(group);
        MapIdeaEndpoints(group);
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
        entry.Suggested = false; // added or edited by hand: Suggest leaves it alone
        return null;
    }

    // ---------- Suggest ----------

    static void MapSuggestEndpoints(RouteGroupBuilder group)
    {
        // Fills every empty dinner (no meal, no leftovers arriving, no note) with a recipe, with
        // leftovers for lunch the next day. Earlier suggestions that weren't kept are replaced.
        group.MapPost("/{id:int}/suggest", async Task<Results<Ok<SuggestResponse>, NotFound>> (int id, RecipesDb db) =>
        {
            var plan = await LoadPlan(db, id);
            if (plan is null)
            {
                return TypedResults.NotFound();
            }

            var replaced = plan.Entries.Where(e => e.Suggested).ToList();
            foreach (var e in replaced)
            {
                plan.Entries.Remove(e);
                db.PlanEntries.Remove(e);
            }

            var suggester = new MealSuggester(
                await LoadCandidates(db, plan), replaced.Select(e => e.RecipeId).OfType<int>(), Random.Shared);
            foreach (var e in plan.Entries)
            {
                suggester.AddExisting(e.DayIndex, e.RecipeId, e.Recipe?.Title ?? e.Title, e.Recipe?.Tags);
            }
            var taken = TakenMeals(plan.Entries);
            // A note on a dinner usually means something special ("guests", "eating out"): leave it to us.
            var notedDinners = plan.Notes.Where(n => n.Slot == MealSlot.Dinner).Select(n => n.DayIndex).ToHashSet();

            int added = 0, unfilled = 0;
            for (var day = 0; day < plan.Days; day++)
            {
                if (taken.Contains(MealOrder(day, MealSlot.Dinner)) || notedDinners.Contains(day))
                {
                    continue;
                }

                var recipe = suggester.Pick(day);
                if (recipe is null)
                {
                    unfilled++;
                    continue;
                }

                plan.Entries.Add(NewDinner(plan, day, recipe.Id, recipe.Title, taken, suggested: true));
                added++;
            }

            if (replaced.Count > 0 || added > 0)
            {
                plan.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();
            }
            return TypedResults.Ok(new SuggestResponse(added, unfilled));
        });

        // Swaps one meal for another suggestion. Day, portions and leftovers stay as they are.
        group.MapPost("/{id:int}/entries/{entryId:int}/reroll",
            async Task<Results<Ok<PlanEntryResponse>, NotFound, ProblemHttpResult>> (int id, int entryId, RecipesDb db) =>
            {
                var plan = await LoadPlan(db, id);
                var entry = plan?.Entries.FirstOrDefault(e => e.Id == entryId);
                if (plan is null || entry is null)
                {
                    return TypedResults.NotFound();
                }

                var suggester = new MealSuggester(await LoadCandidates(db, plan), [], Random.Shared);
                foreach (var e in plan.Entries.Where(e => e != entry))
                {
                    suggester.AddExisting(e.DayIndex, e.RecipeId, e.Recipe?.Title ?? e.Title, e.Recipe?.Tags);
                }
                if (entry.RecipeId is int current)
                {
                    suggester.Exclude(current);
                }

                var pick = suggester.Pick(entry.DayIndex);
                if (pick is null)
                {
                    return TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity,
                        title: "No other recipe to suggest", detail: "Every recipe is already in this plan.");
                }

                entry.Recipe = await db.Recipes.FindAsync(pick.Id);
                entry.RecipeId = pick.Id;
                entry.Title = pick.Title;
                entry.Url = null;
                entry.Suggested = true;
                plan.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync();

                return TypedResults.Ok(PlanEntryResponse.From(entry));
            });

        // Keeps a suggestion: Suggest won't replace it any more.
        group.MapPost("/{id:int}/entries/{entryId:int}/keep", async Task<Results<NoContent, NotFound>> (int id, int entryId, RecipesDb db) =>
        {
            var updated = await db.PlanEntries
                .Where(e => e.Id == entryId && e.MealPlanId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.Suggested, false));
            return updated == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
        });

        group.MapPost("/{id:int}/keep", async Task<Results<NoContent, NotFound>> (int id, RecipesDb db) =>
        {
            if (!await db.MealPlans.AnyAsync(p => p.Id == id))
            {
                return TypedResults.NotFound();
            }
            await db.PlanEntries
                .Where(e => e.MealPlanId == id && e.Suggested)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.Suggested, false));
            return TypedResults.NoContent();
        });
    }

    // MealOrder of every meal that already has something to eat: a meal, or leftovers arriving.
    static HashSet<int> TakenMeals(IEnumerable<PlanEntry> entries)
    {
        var taken = new HashSet<int>();
        foreach (var e in entries)
        {
            taken.Add(MealOrder(e.DayIndex, e.Slot));
            if (e.LeftoversDayIndex is int leftoversDay && e.LeftoversSlot is MealSlot leftoversSlot)
            {
                taken.Add(MealOrder(leftoversDay, leftoversSlot));
            }
        }
        return taken;
    }

    // A dinner cooked for two meals: leftovers for lunch the next day, when that lunch is free
    // and still in the plan. Marks what it fills in `taken`.
    static PlanEntry NewDinner(MealPlan plan, int day, int recipeId, string title, HashSet<int> taken, bool suggested)
    {
        var next = day + 1;
        taken.Add(MealOrder(day, MealSlot.Dinner));
        var leftovers = next < plan.Days && taken.Add(MealOrder(next, MealSlot.Lunch));
        return new PlanEntry
        {
            DayIndex = day,
            Slot = MealSlot.Dinner,
            RecipeId = recipeId,
            Title = title,
            Portions = leftovers ? People * 2 : People,
            LeftoversDayIndex = leftovers ? next : null,
            LeftoversSlot = leftovers ? MealSlot.Lunch : null,
            Suggested = suggested,
        };
    }

    // ---------- Ideas from other sites ----------

    static void MapIdeaEndpoints(RouteGroupBuilder group)
    {
        // A fresh handful of recipes from lamaistas.lt to try: not imported yet, dinners only,
        // and the meats this plan has least of first.
        group.MapGet("/{id:int}/ideas", async Task<Results<Ok<List<RecipeIdeaResponse>>, NotFound, ProblemHttpResult>> (
            int id, RecipesDb db, RecipeIdeas ideas, CancellationToken ct, ILogger<RecipeIdeas> logger) =>
        {
            var plan = await LoadPlan(db, id);
            if (plan is null)
            {
                return TypedResults.NotFound();
            }

            List<RecipeIdea> found;
            try
            {
                found = await ideas.FetchAsync(Random.Shared, ct);
            }
            catch (WebFetchException e)
            {
                logger.LogInformation("Loading recipe ideas failed: {Reason}", e.Message);
                return TypedResults.Problem(e.Message, statusCode: StatusCodes.Status502BadGateway,
                    title: "Couldn't load ideas");
            }

            var imported = (await db.Recipes.Where(r => r.SourceUrl != null).Select(r => r.SourceUrl!).ToListAsync(ct))
                .Concat(plan.Entries.Where(e => e.Url != null).Select(e => e.Url!))
                .Select(SameRecipeKey)
                .ToHashSet();
            var proteinCounts = plan.Entries
                .Select(e => MealSuggester.ProteinOf(e.Recipe?.Title ?? e.Title, e.Recipe?.Tags ?? []))
                .OfType<string>()
                .CountBy(p => p)
                .ToDictionary();

            var result = found
                .Where(i => !imported.Contains(SameRecipeKey(i.Url)) && MealSuggester.IsMainMeal(i.Title, []))
                .Select(i => new RecipeIdeaResponse(i.Title, i.Url, i.ImageUrl, MealSuggester.ProteinOf(i.Title, [])))
                .OrderBy(_ => Random.Shared.Next())
                .OrderBy(i => i.Protein is null ? 0.5 : proteinCounts.GetValueOrDefault(i.Protein)) // stable: keeps the shuffle within a group
                .Take(IdeaCount)
                .ToList();
            return TypedResults.Ok(result);
        });

        // Puts a recipe into one dinner (after importing an idea). A suggestion that wasn't kept
        // gives way; a meal planned by hand doesn't.
        group.MapPost("/{id:int}/dinners",
                async Task<Results<Created<PlanEntryResponse>, NotFound, ValidationProblem>> (int id, PlaceDinnerInput input, RecipesDb db) =>
                {
                    var plan = await LoadPlan(db, id);
                    if (plan is null)
                    {
                        return TypedResults.NotFound();
                    }
                    if (input.DayIndex >= plan.Days)
                    {
                        return Invalid(nameof(PlaceDinnerInput.DayIndex), $"The plan has {plan.Days} days.");
                    }
                    var recipe = await db.Recipes.FindAsync(input.RecipeId);
                    if (recipe is null)
                    {
                        return Invalid(nameof(PlaceDinnerInput.RecipeId), "That recipe doesn't exist (any more).");
                    }

                    var replaced = plan.Entries.Where(e => e.Suggested && e.DayIndex == input.DayIndex && e.Slot == MealSlot.Dinner).ToList();
                    var rest = plan.Entries.Except(replaced).ToList();
                    var taken = TakenMeals(rest);
                    if (taken.Contains(MealOrder(input.DayIndex, MealSlot.Dinner)))
                    {
                        return Invalid(nameof(PlaceDinnerInput.DayIndex), "That dinner already has a meal.");
                    }

                    foreach (var e in replaced)
                    {
                        plan.Entries.Remove(e);
                        db.PlanEntries.Remove(e);
                    }
                    var entry = NewDinner(plan, input.DayIndex, recipe.Id, recipe.Title, taken, suggested: false);
                    entry.Recipe = recipe;
                    plan.Entries.Add(entry);
                    plan.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync();

                    return TypedResults.Created($"/api/plans/{id}/entries/{entry.Id}", PlanEntryResponse.From(entry));
                })
            .ProducesValidationProblem();
    }

    const int IdeaCount = 12;

    // The same recipe page, however the link was written (http/https, www, trailing slash, case).
    static string SameRecipeKey(string url) =>
        Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u)
            ? (u.Host.StartsWith("www.") ? u.Host[4..] : u.Host).ToLowerInvariant() + u.AbsolutePath.TrimEnd('/').ToLowerInvariant()
            : url.Trim().ToLowerInvariant();

    // Every recipe, marked Recent when another plan has it within RecentDays of this plan
    // (before it, or after it when the next plan is already made).
    static async Task<List<SuggestCandidate>> LoadCandidates(RecipesDb db, MealPlan plan)
    {
        var from = plan.StartDate.AddDays(-MealSuggester.RecentDays);
        var to = plan.StartDate.AddDays(plan.Days + MealSuggester.RecentDays);
        var earliestStart = from.AddDays(-MealPlan.MaxDays); // a plan starting here can still reach `from`

        var nearby = await db.PlanEntries
            .AsNoTracking()
            .Where(e => e.MealPlanId != plan.Id && e.RecipeId != null
                && e.MealPlan.StartDate >= earliestStart && e.MealPlan.StartDate < to)
            .Select(e => new { RecipeId = e.RecipeId!.Value, e.MealPlan.StartDate, e.DayIndex })
            .ToListAsync();
        var recent = nearby
            .Where(e => e.StartDate.AddDays(e.DayIndex) is var date && date >= from && date < to)
            .Select(e => e.RecipeId)
            .ToHashSet();

        var recipes = await db.Recipes
            .AsNoTracking()
            .Select(r => new { r.Id, r.Title, r.Tags, r.Favourite })
            .ToListAsync();
        return recipes.Select(r => new SuggestCandidate(r.Id, r.Title, r.Tags, r.Favourite, recent.Contains(r.Id))).ToList();
    }

    // Meals in time order: day 0 lunch = 0, day 0 dinner = 1, day 1 lunch = 2, ...
    static int MealOrder(int dayIndex, MealSlot slot) => dayIndex * 2 + (int)slot;

    static bool IsWebLink(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
