using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Recipes.Api;

// Sent as "Lunch" / "Dinner" in JSON (not 0 / 1), stored as text in the database (see RecipesDb).
[JsonConverter(typeof(JsonStringEnumConverter<MealSlot>))]
public enum MealSlot
{
    Lunch,
    Dinner,
}

// A plan covers Days days starting at StartDate (the shopping day, not necessarily a Monday).
public class MealPlan
{
    public const int MaxDays = 14;

    public int Id { get; set; }
    public DateOnly StartDate { get; set; }
    public int Days { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<PlanEntry> Entries { get; set; } = [];
    public List<PlanNote> Notes { get; set; } = [];
}

// A note on one meal slot ("eating alone", "busy, something quick"). At most one per slot.
public class PlanNote
{
    public const int MaxLength = 500;

    public int Id { get; set; }
    public int MealPlanId { get; set; }
    public MealPlan MealPlan { get; set; } = null!;
    public int DayIndex { get; set; }
    public MealSlot Slot { get; set; }
    public required string Text { get; set; }
}

// One meal in a plan. Three kinds:
//   recipe from the app  → RecipeId set (Title keeps a copy, so it survives the recipe being deleted)
//   external recipe       → Title + Url
//   free text ("šaltekai") → Title only
public class PlanEntry
{
    public int Id { get; set; }
    public int MealPlanId { get; set; }
    public MealPlan MealPlan { get; set; } = null!;
    public int DayIndex { get; set; } // 0 = the plan's StartDate
    public MealSlot Slot { get; set; }
    public int? RecipeId { get; set; }
    public Recipe? Recipe { get; set; }
    public required string Title { get; set; }
    public string? Url { get; set; }
    public int Portions { get; set; }

    // Where the leftovers get eaten (both null = no leftovers). Must be a later meal in the same plan.
    public int? LeftoversDayIndex { get; set; }
    public MealSlot? LeftoversSlot { get; set; }

    // Picked by Suggest and not kept yet: Suggest again, or swapping it, may replace it.
    // Meals you add, edit or keep yourself are never replaced.
    public bool Suggested { get; set; }
}

public record PlanInput([Required] DateOnly? StartDate, [Range(1, MealPlan.MaxDays)] int Days);

// Creating a plan can start from a copy of another plan's meals and notes.
public record NewPlanInput([Required] DateOnly? StartDate, [Range(1, MealPlan.MaxDays)] int Days, int? CopyFromPlanId);

public record PlanEntryInput(
    [Range(0, MealPlan.MaxDays - 1)] int DayIndex,
    [Required] MealSlot? Slot,
    int? RecipeId,
    [StringLength(200)] string? Title,
    [StringLength(2000)] string? Url,
    [Range(1, 100)] int Portions,
    [Range(0, MealPlan.MaxDays - 1)] int? LeftoversDayIndex,
    MealSlot? LeftoversSlot);

// Empty or missing Text removes the note.
public record PlanNoteInput(
    [Range(0, MealPlan.MaxDays - 1)] int DayIndex,
    [Required] MealSlot? Slot,
    [StringLength(PlanNote.MaxLength)] string? Text);

public record PlanNoteResponse(int DayIndex, MealSlot Slot, string Text)
{
    public static PlanNoteResponse From(PlanNote n) => new(n.DayIndex, n.Slot, n.Text);
}

// Meals: the plan's dish titles in plan order, each once (leftovers aren't entries, so they don't repeat).
public record PlanSummary(int Id, DateOnly StartDate, int Days, int EntryCount, List<string> Meals);

public record PlanResponse(int Id, DateOnly StartDate, int Days, DateTime CreatedAt, DateTime UpdatedAt,
    List<PlanEntryResponse> Entries, List<PlanNoteResponse> Notes)
{
    public static PlanResponse From(MealPlan p) =>
        new(p.Id, p.StartDate, p.Days, p.CreatedAt, p.UpdatedAt,
            p.Entries
                .OrderBy(e => e.DayIndex)
                .ThenBy(e => e.Slot)
                .ThenBy(e => e.Id)
                .Select(PlanEntryResponse.From)
                .ToList(),
            p.Notes
                .OrderBy(n => n.DayIndex)
                .ThenBy(n => n.Slot)
                .Select(PlanNoteResponse.From)
                .ToList());
}

// Title, PhotoUrl and RecipeServings come from the linked recipe when there is one,
// so renaming a recipe shows up in plans too.
public record PlanEntryResponse(int Id, int DayIndex, MealSlot Slot, int? RecipeId, string Title, string? Url,
    int Portions, int? LeftoversDayIndex, MealSlot? LeftoversSlot, string? PhotoUrl, int? RecipeServings, bool Suggested)
{
    public static PlanEntryResponse From(PlanEntry e) =>
        new(e.Id, e.DayIndex, e.Slot, e.RecipeId, e.Recipe?.Title ?? e.Title, e.Url, e.Portions,
            e.LeftoversDayIndex, e.LeftoversSlot,
            RecipeExtensions.PhotoUrlFor(e.Recipe?.PhotoFileName), e.Recipe?.Servings, e.Suggested);
}

// Puts a recipe into the dinner on DayIndex (used after importing a recipe idea).
public record PlaceDinnerInput([Range(0, MealPlan.MaxDays - 1)] int DayIndex, [Required] int? RecipeId);

// Added: dinners Suggest filled. Unfilled: empty dinners it found no recipe for.
public record SuggestResponse(int Added, int Unfilled);
