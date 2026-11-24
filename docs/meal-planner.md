# Meal planner: plan and ideas

Goal: spend less time planning meals each week. The planner replaces the old workflow
(recipes and links typed into iPhone Notes, ingredients copied by hand into Reminders).

The target workflow:

1. Press one button to get a suggested plan.
2. Edit it as needed.
3. Open the shopping list in the shop.

## How we eat (drives the whole design)

- **2 people.**
- **Cook once, eat twice.** Dinner on day N also covers lunch on day N+1. So the planner
  plans *cooks*, not 14 separate meal slots, and fills in the leftover meals itself.
- A plan starts on the **shopping day**, not on a Monday, and runs for N days (default 5).

## Key decisions

- **`Recipe.Servings` = how many of *our* portions the recipe makes as written**, not
  what the website says. If 1 kg of pork feeds us for two days, that recipe's Servings is 4.
  This is what makes scaling work.
- **One portion = one person, one meal.** A dinner with leftovers is 4 portions, and a
  single meal is 2. `PEOPLE = 2` lives in `web/src/plan.ts`.
- **Scale factor = planned portions ÷ recipe servings** (phase 2). Recipes with no
  servings are not scaled and get flagged in the list as "set servings".
- **Entries belong to a day number, not a date.** Moving a plan's start date moves the
  whole plan.
- **Ingredients stay free text.** Phase 2 parses them on a best-effort basis rather than
  forcing a structured ingredient editor.

## Phases

| Phase | Scope | Replaces / gives | Status |
|---|---|---|---|
| 1 | Plan page with manual entries and automatic leftovers | iPhone Notes | ✅ Done |
| 2 | Ingredient parser, scaling, basic shopping list | Reminders | Next |
| 3 | One-click **Suggest** with lock and reroll | The "less time planning" goal | |
| 4 | Staples, check-at-home step, manual merge, shop mode | A list you can trust | |
| 5 | Optional AI help | Nice to have | Later |

### Phase 1: plan page ✅

What was built:

- **Three kinds of plan entry:**
  - a recipe from the app, which links to the recipe
  - an external link (title + URL, for example a lamaistas.lt recipe)
  - plain text ("šaltekai", "picos (užsakom)")
- **Leftovers:** each meal can send leftovers to any later meal in the plan. By default a
  dinner sends them to lunch the next day. Leftovers show up in the target slot, labelled
  "Leftovers from dinner the day before", and so on.
- **Portions per entry:** they follow the leftovers choice (4 with leftovers, 2 without)
  until you type your own number.
- **Notes:** one per meal slot ("Valgau vienas", "Svečiai, gaminti 6 porcijas"). They also
  show in the add-meal dialog, where you choose portions.
- **Plans list:**
  - each plan's dishes
  - a "This week" badge (green) and an "Upcoming" badge (blue)
  - **Reuse:** a new plan can start as a copy of an older one, with meals, leftovers and
    notes on the same day numbers
- **Housekeeping:**
  - the header's **Plan** link opens the plan covering today
  - change dates
  - delete, with a confirmation step for plans, meals and notes

Code: `api/MealPlan.cs`, `api/PlanEndpoints.cs`, `web/src/plan.ts`, `web/src/planData.ts`,
`web/src/routes/PlanList.tsx`, `web/src/routes/PlanDetail.tsx`,
`web/src/components/EntryDialog.tsx`.

### Phase 2: shopping list (next)

This is the riskiest phase. **Test the parser against our real ingredient lines before
building the UI.**

1. **Parse each ingredient line when it's read:**
   - a leading number, including "1,5" and "½"
   - an optional known unit: g, kg, ml, l, vnt, v. š., a. š., šaukštelis, žiupsnelis
   - the rest is the name

   A line that doesn't parse ("druskos pagal skonį") is shown unscaled, with "(×2)" next to it.
   Lines ending with ":" are group headings, not ingredients. The recipe page already
   treats them that way.
2. **Scale** each recipe entry by portions ÷ servings. Leftover slots add nothing, because
   the cooked meal's portions already include them.
3. **Merge only exact matches:** the same name after normalisation (lowercase, no accents,
   like `TextNormalizer`) and the same unit. Lithuanian endings (kiauliena / kiaulienos)
   make clever matching unreliable. Instead, sort the list alphabetically so
   near-duplicates sit next to each other.
4. **Save the list when it's generated** (a `ShoppingItem` table per plan), so ticks and
   edits persist. If the plan changes, **Regenerate** adds new items and keeps the ticks.
5. **Manual items** not tied to a recipe (milk, toilet paper).
6. External-link and text entries have no ingredients. Allow typing a few ingredient
   lines for them, or just rely on manual items.

Data model sketch:

```
ShoppingItem  Id, MealPlanId, Name, Quantity?, Unit?, Checked, Hidden, SourceEntryIds, IsManual
```

### Phase 3: one-click Suggest

A rule-based suggester. AI isn't needed for this.

- **Pick N recipes** for the plan's empty dinners.
- **Skip recipes cooked in the last 2 to 3 weeks**, using past plans as the history. This
  is the biggest win for variety.
- **Vary the main protein** with tags (vištiena, kiauliena, jautiena, žuvis, vegetariška):
  no three pork dishes in a row.
- **Optional weighting:** a ⭐ favourite flag on recipes, or a "cooked often" count.
- **Editing loop:** 🔒 lock an entry, 🔄 re-roll just that one, and pressing **Suggest**
  again refills only unlocked entries. This lock-and-reroll loop is what turns
  30 minutes of thinking into 2 minutes.
- **Respect notes:** for example, skip slots that already have entries.

Data needed: `Locked` on `PlanEntry`, and `Favourite` on `Recipe`.

### Phase 4: a list you can trust

- **Staples list:** mark salt, pepper, oil and similar items once as "always have"; they
  are hidden by default.
- **"Check at home" step before the shop:** go through the list once and swipe away what
  you already have.
- **Manual merge:** tap two lines to merge them ("kiaulienos" + "kiauliena").
- **Shop mode:**
  - big checkboxes
  - ticked items drop to the bottom
  - optional grouping (meat, vegetables, dairy)
  - works on a phone in the shop: installable as a PWA, and ticks sync if both of us use it

### Phase 5: later ideas

- AI help parsing ingredient lines the rule-based parser can't read.
- Import a recipe from a URL (for example lamaistas.lt) instead of typing it in.
- "Use up what's in the fridge": suggest recipes from the ingredients you have.
- A setting for household size, instead of the `PEOPLE = 2` constant.
- An "Add to plan" button on the recipe page.
- Multiple leftover meals from one cook (for example, 6 portions for 3 meals).
