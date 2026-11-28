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
| 2 | Ingredients overview: every meal's ingredients on one page | Copying into Reminders by hand | ✅ Done |
| 3 | One-click **Suggest** with keep and swap | The "less time planning" goal | ✅ Done |
| 4 | Maybe later: automatic shopping list (parser, scaling, staples, shop mode) | Reminders | On hold |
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
  - the header's **Plan** link opens the plan covering today (or the next one coming up) at
    `/plan`. The page is shown there without a redirect, so the address stays `/plan`. That
    makes it a link you can share or add to the home screen: it always opens the current
    plan. The page's forms post to `/plans/{id}`, so they work from both addresses.
  - home screen: `web/public/manifest.webmanifest` opens `/plan` full screen, with the icons
    `apple-touch-icon.png`, `icon-192.png` and `icon-512.png`. They're rendered from
    `app-icon.svg`.
  - change dates
  - delete, with a confirmation step for plans, meals and notes

Code: `api/MealPlan.cs`, `api/PlanEndpoints.cs`, `web/src/plan.ts`, `web/src/planData.ts`,
`web/src/routes/PlanList.tsx`, `web/src/routes/PlanDetail.tsx`,
`web/src/components/EntryDialog.tsx`.

### Phase 2: ingredients overview ✅

We changed the plan here (24 Nov 2026). Instead of an automatic shopping list, the plan has
an **Ingredients** button that opens one page listing every cooked meal's ingredients.
We still write the shopping list ourselves and decide what to buy, but everything is in
one place.

- **Each meal is shown once.** Leftovers aren't listed again. Each meal shows its name, day and meal.
- **What each kind of meal shows:**
  - an app recipe shows its ingredient lines as written, including "For the sauce:" group
    headings
  - an external recipe shows just its link
  - a plain-text meal shows "No recipe"
- **A short hint when planned portions differ from the recipe's servings.** No scaling:
  you adjust amounts yourself.
- **Tick what you already have.** Ticks aren't saved.
- **Copy list** copies the unticked lines, one per line, so pasting into Reminders makes one
  reminder each. External recipes are copied as "Title: URL".
- **No backend changes:** the page fetches each distinct recipe through the existing
  recipe endpoint.

Code: `web/src/routes/PlanIngredients.tsx`, `planIngredientsLoader` in `web/src/planData.ts`,
`web/src/ingredients.ts`.

### The original phase 2 idea: automatic shopping list (on hold)

Kept here in case the overview isn't enough. This is the riskiest part.
**Test the parser against our real ingredient lines before building the UI.**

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

### Phase 3: one-click Suggest ✅

A rule-based suggester, no AI. Built 24 Nov 2026.

- **Suggest dinners** (a panel above the days, shown only on plans that haven't started yet) fills every *empty* dinner:
  - empty = no meal, no leftovers arriving there, and **no note** (a note on a dinner usually
    means something special, so it's left for us)
  - each suggestion is 4 portions with leftovers for the next day's lunch, unless that lunch is
    already planned or falls outside the plan (then 2 portions, no leftovers)
- **How recipes are picked**, most important rule first. Each rule gives way when following it
  would leave nothing to pick:
  1. never a recipe that's already in the plan
  2. prefer recipes not in another plan within **21 days** (before or after this plan)
  3. vary the main protein: not the same as the day before or after, and at most 2 of one
     protein per plan. The protein is read from the title and tags (vištiena, kiauliena,
     jautiena, žuvis, aviena, vegetariška and a few related words; `MealSuggester.Proteins`)
  4. ⭐ favourites are 3 times as likely
  - desserts, baking, breakfasts and drinks are never suggested (words like pyragas, tortas,
    pusryčiai in the title or tags)
- **Editing loop:** suggested meals have a dashed outline and two buttons:
  - **Swap**: another recipe for that day, by the same rules; portions and leftovers stay
  - **Keep**: it becomes a normal meal
  - **Suggest again** replaces every suggestion that wasn't kept, and picks the replaced
    recipes only as a last resort. **Keep all** keeps everything.
  - meals added or edited by hand are never replaced (editing a suggestion keeps it)
- **Favourites:** a star button on the recipe page; starred recipes show a star on their card.

We swapped the original "🔒 lock" idea for "suggested until kept": one flag
(`PlanEntry.Suggested`), and nothing to do for meals you add yourself.

Code: `api/MealSuggester.cs` (the rules), `MapSuggestEndpoints` in `api/PlanEndpoints.cs`
(`POST /api/plans/{id}/suggest`, `…/entries/{entryId}/reroll`, `…/entries/{entryId}/keep`,
`/api/plans/{id}/keep`), `PUT /api/recipes/{id}/favourite`, `SuggestPanel` and
`SuggestionActions` in `web/src/routes/PlanDetail.tsx`.

Ideas for later: suggest lunches too, a "quick" tag for busy days, prefer recipes with
servings set, and "cooked N times" in the weighting.

### Extra: new recipe ideas from lamaistas.lt ✅

Added 24 Nov 2026, next to Suggest, for when we want something new instead of our usual recipes.

- **Fetch ideas** (under the Suggest panel, so also only before the plan starts) shows 12 recipe cards (photo + title) in a row you
  swipe sideways. Tapping a card opens the recipe on lamaistas.lt. **Fetch new ideas** gets
  another handful.
- **Where they come from:** one random listing page from each of two random dinner categories
  (karšti patiekalai, troškiniai, apkepai, sriubos, sveiki receptai; `RecipeIdeas.Categories`).
  The site has no recipe feed, so the app reads the listing cards. It asks like the site's
  own "Rodyti daugiau receptų" button (`X-Requested-With: XMLHttpRequest`), which returns
  only that page's cards. Each page is cached for a day, so the site is barely touched.
- **Filtered:** recipes already imported (matched by source link) and desserts or drinks
  (the same word list as Suggest). Meats this plan has least of come first.
- **Add to plan:** pick a dinner (free ones, or one with an unkept suggestion, which it
  replaces). The import form opens with the recipe filled in. **Create recipe** saves it,
  puts it into that dinner with leftovers for the next lunch, and returns to the plan.
- Nothing is saved while browsing. The last ideas are kept for the browser tab, so they're
  still there after importing one.
- **If lamaistas changes its page layout**, the parser finds nothing and the slider shows an
  error; nothing else breaks. Fix `RecipeIdeas.ParseListing` (there's a test with the card markup).

Code: `api/RecipeIdeas.cs`, `MapIdeaEndpoints` in `api/PlanEndpoints.cs`
(`GET /api/plans/{id}/ideas`, `POST /api/plans/{id}/dinners`), `web/src/components/RecipeIdeas.tsx`,
the placement part of `newRecipeLoader` and `saveRecipe` in `web/src/data.ts`.

### Phase 4: a list you can trust (on hold, goes with the automatic shopping list)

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
- ~~Import a recipe from a URL~~: ✅ done without AI (24 Nov 2026). It reads the schema.org recipe data
  that sites like lamaistas.lt embed (`api/RecipeImporter.cs`). AI could still help with pages that lack it.
- "Use up what's in the fridge": suggest recipes from the ingredients you have.
- A setting for household size, instead of the `PEOPLE = 2` constant.
- An "Add to plan" button on the recipe page.
- Multiple leftover meals from one cook (for example, 6 portions for 3 meals).
