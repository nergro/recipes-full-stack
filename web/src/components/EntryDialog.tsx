import { useEffect, useMemo, useRef, useState } from 'react'
import { useFetcher } from 'react-router'
import { MAX_PORTIONS, type MealSlot, type PlanEntry, type RecipeSummary } from '../api.ts'
import {
  defaultLeftovers,
  defaultPortions,
  describeMeal,
  formatDay,
  leftoversOf,
  mealAt,
  mealOrder,
  normalize,
  type Meal,
  type PlanDay,
} from '../plan.ts'
import type { PlanActionData } from '../planData.ts'
import PhotoPlaceholder from './PhotoPlaceholder.tsx'

/** What the dialog edits: an existing entry, or an empty slot to fill. */
export type EntryTarget = { entry?: PlanEntry; dayIndex: number; slot: MealSlot }

type Props = {
  startDate: string
  days: PlanDay[]
  recipes: RecipeSummary[]
  target: EntryTarget
  /** Where the form posts: the plan's route. */
  action: string
  onClose: () => void
}

export default function EntryDialog({ startDate, days, recipes, target, action, onClose }: Props) {
  const { entry } = target
  const dialogRef = useRef<HTMLDialogElement>(null)
  const fetcher = useFetcher<PlanActionData>()
  const saving = fetcher.state !== 'idle'
  const errors = fetcher.data && !fetcher.data.ok ? fetcher.data.errors : {}

  const [kind, setKind] = useState<'recipe' | 'other'>(entry && entry.recipeId === null ? 'other' : 'recipe')
  const [recipeId, setRecipeId] = useState<number | null>(entry?.recipeId ?? null)
  const [query, setQuery] = useState('')
  const [meal, setMeal] = useState<Meal>({ dayIndex: target.dayIndex, slot: target.slot })
  const [leftovers, setLeftovers] = useState<Meal | null>(() =>
    entry ? leftoversOf(entry) : defaultLeftovers(target, days.length),
  )
  const [portions, setPortions] = useState(String(entry?.portions ?? defaultPortions(leftovers !== null)))

  useEffect(() => {
    const dialog = dialogRef.current
    if (dialog && !dialog.open) {
      dialog.showModal()
      // showModal focuses the first control; start on the title instead, so no field is
      // active and a phone doesn't open its keyboard until you tap a field.
      dialog.querySelector<HTMLElement>('#entry-dialog-title')?.focus()
    }
  }, [])

  // Saved: the page's loader has reloaded the plan, so the dialog can go.
  useEffect(() => {
    if (fetcher.state === 'idle' && fetcher.data?.ok) onClose()
  }, [fetcher.state, fetcher.data, onClose])

  const matches = useMemo(() => {
    const q = normalize(query.trim())
    if (!q) return recipes
    return recipes.filter((r) => normalize(`${r.title} ${r.tags.join(' ')}`).includes(q))
  }, [recipes, query])

  const selected = recipes.find((r) => r.id === recipeId)

  // Every meal after this one in the plan, for the leftovers choice.
  const laterMeals: Meal[] = []
  for (let order = mealOrder(meal) + 1; order < days.length * 2; order++) laterMeals.push(mealAt(order))

  // Portions follow leftovers (4 with, 2 without) until you type your own number.
  function changeLeftovers(next: Meal | null) {
    if (Number(portions) === defaultPortions(leftovers !== null)) {
      setPortions(String(defaultPortions(next !== null)))
    }
    setLeftovers(next)
  }

  // Moving the meal moves its leftovers along: "lunch tomorrow" stays "lunch tomorrow".
  function changeMeal(next: Meal) {
    if (leftovers) {
      const moved = mealAt(mealOrder(next) + mealOrder(leftovers) - mealOrder(meal))
      changeLeftovers(moved.dayIndex < days.length ? moved : null)
    }
    setMeal(next)
  }

  const heading = entry ? 'Edit meal' : `Add ${target.slot.toLowerCase()} · ${formatDay(days[target.dayIndex].date)}`

  return (
    <dialog ref={dialogRef} className="entry-dialog" onClose={onClose} aria-labelledby="entry-dialog-title">
      <fetcher.Form method="post" action={action} className="entry-form" noValidate>
        <input type="hidden" name="intent" value={entry ? 'update-entry' : 'add-entry'} />
        {entry && <input type="hidden" name="entryId" value={entry.id} />}

        <h2 id="entry-dialog-title" tabIndex={-1}>
          {heading}
        </h2>

        <div className="segmented" role="radiogroup" aria-label="What to eat">
          <label>
            <input type="radio" name="kind" value="recipe" checked={kind === 'recipe'} onChange={() => setKind('recipe')} />
            My recipe
          </label>
          <label>
            <input type="radio" name="kind" value="other" checked={kind === 'other'} onChange={() => setKind('other')} />
            Link or text
          </label>
        </div>

        {kind === 'recipe' ? (
          <div className={errors.recipeId ? 'field invalid' : 'field'}>
            <input type="hidden" name="recipeId" value={recipeId ?? ''} />
            <label htmlFor="recipe-search">Recipe</label>
            <input
              id="recipe-search"
              type="search"
              placeholder="Search by title or tag"
              value={query}
              onChange={(e) => setQuery(e.currentTarget.value)}
              autoComplete="off"
            />
            {recipes.length === 0 ? (
              <p className="hint">No recipes yet. Use “Link or text” instead.</p>
            ) : (
              <ul className="recipe-picker" aria-label="Recipes">
                {matches.map((r) => (
                  <li key={r.id}>
                    <label className={r.id === recipeId ? 'picked' : undefined}>
                      <input
                        type="radio"
                        name="recipePick"
                        checked={r.id === recipeId}
                        onChange={() => setRecipeId(r.id)}
                        className="visually-hidden"
                      />
                      <span className="entry-thumb">
                        {r.photoUrl ? <img src={r.photoUrl} alt="" loading="lazy" /> : <PhotoPlaceholder title={r.title} />}
                      </span>
                      <span className="picker-title">{r.title}</span>
                      {r.servings !== null && <span className="picker-meta">{r.servings} serv.</span>}
                    </label>
                  </li>
                ))}
                {matches.length === 0 && <li className="hint picker-empty">No recipe matches “{query}”.</li>}
              </ul>
            )}
            {errors.recipeId && <p className="field-error">{errors.recipeId}</p>}
          </div>
        ) : (
          <>
            <div className={errors.title ? 'field invalid' : 'field'}>
              <label htmlFor="entry-title">What you'll eat</label>
              <input
                id="entry-title"
                name="title"
                maxLength={200}
                defaultValue={entry?.recipeId === null ? entry.title : ''}
                placeholder="Šaltekai"
                autoFocus
              />
              {errors.title && <p className="field-error">{errors.title}</p>}
            </div>
            <div className={errors.url ? 'field invalid' : 'field'}>
              <label htmlFor="entry-url">
                Link <span className="muted">(optional)</span>
              </label>
              <input
                id="entry-url"
                name="url"
                type="url"
                inputMode="url"
                maxLength={2000}
                defaultValue={entry?.url ?? ''}
                placeholder="https://www.lamaistas.lt/receptas/…"
              />
              {errors.url && <p className="field-error">{errors.url}</p>}
            </div>
          </>
        )}

        <div className="entry-when">
          <div className={errors.dayIndex ? 'field invalid' : 'field'}>
            <label htmlFor="entry-day">Day</label>
            <select
              id="entry-day"
              name="dayIndex"
              value={meal.dayIndex}
              onChange={(e) => changeMeal({ ...meal, dayIndex: Number(e.currentTarget.value) })}
            >
              {days.map((d) => (
                <option key={d.index} value={d.index}>
                  {formatDay(d.date)}
                </option>
              ))}
            </select>
            {errors.dayIndex && <p className="field-error">{errors.dayIndex}</p>}
          </div>
          <div className="field">
            <label htmlFor="entry-slot">Meal</label>
            <select
              id="entry-slot"
              name="slot"
              value={meal.slot}
              onChange={(e) => changeMeal({ ...meal, slot: e.currentTarget.value as MealSlot })}
            >
              <option value="Lunch">Lunch</option>
              <option value="Dinner">Dinner</option>
            </select>
          </div>
          <div className={errors.portions ? 'field invalid' : 'field'}>
            <label htmlFor="entry-portions">Portions</label>
            <input
              id="entry-portions"
              name="portions"
              type="number"
              inputMode="numeric"
              min={1}
              max={MAX_PORTIONS}
              value={portions}
              onChange={(e) => setPortions(e.currentTarget.value)}
            />
          </div>
        </div>
        {errors.portions && <p className="field-error">{errors.portions}</p>}

        <div className={errors.leftoversDayIndex ? 'field invalid' : 'field'}>
          <label htmlFor="entry-leftovers">Leftovers eaten</label>
          <select
            id="entry-leftovers"
            name="leftovers"
            value={leftovers ? mealValue(leftovers) : ''}
            onChange={(e) => {
              const value = e.currentTarget.value
              changeLeftovers(laterMeals.find((m) => mealValue(m) === value) ?? null)
            }}
          >
            <option value="">No leftovers</option>
            {laterMeals.map((m) => (
              <option key={mealValue(m)} value={mealValue(m)}>
                {capitalize(describeMeal(m, meal, startDate))}
              </option>
            ))}
          </select>
          {errors.leftoversDayIndex && <p className="field-error">{errors.leftoversDayIndex}</p>}
        </div>

        {days[meal.dayIndex].notes[meal.slot] && (
          <p className="meal-note dialog-note">{days[meal.dayIndex].notes[meal.slot]}</p>
        )}

        {kind === 'recipe' && selected && (
          <p className="hint">
            {selected.servings === null
              ? `“${selected.title}” has no servings set yet. Set it so the shopping list can scale it later.`
              : `The recipe as written makes ${selected.servings} ${selected.servings === 1 ? 'serving' : 'servings'}.`}
          </p>
        )}

        {errors.form && <p className="form-error">{errors.form}</p>}

        <div className="form-actions">
          <button type="submit" className="button primary" disabled={saving}>
            {saving ? 'Saving…' : entry ? 'Save' : 'Add'}
          </button>
          <button type="button" className="button ghost" onClick={() => dialogRef.current?.close()}>
            Cancel
          </button>
        </div>
      </fetcher.Form>
    </dialog>
  )
}

/** "4:Lunch", the leftovers <select> value (see readLeftovers in planData.ts). */
function mealValue(meal: Meal) {
  return `${meal.dayIndex}:${meal.slot}`
}

function capitalize(text: string) {
  return text.charAt(0).toUpperCase() + text.slice(1)
}
