import { useEffect, useState } from 'react'
import { Link, useLoaderData } from 'react-router'
import type { PlanEntry, Recipe } from '../api.ts'
import { groupHeading } from '../ingredients.ts'
import { addDays, formatDay, formatPlanRange } from '../plan.ts'
import type { planIngredientsLoader } from '../planData.ts'

// Every cooked meal's ingredients in one place, to write the shopping list from.
// Leftovers aren't entries, so they're not listed twice.
export default function PlanIngredients() {
  const { plan, recipesById } = useLoaderData<typeof planIngredientsLoader>()
  // Ticked lines = "already have". Not saved; it's just for writing the list.
  const [have, setHave] = useState<ReadonlySet<string>>(new Set())
  const [copyState, setCopyState] = useState<'idle' | 'copied' | 'failed'>('idle')

  useEffect(() => {
    if (copyState !== 'copied') return
    const timer = window.setTimeout(() => setCopyState('idle'), 2000)
    return () => window.clearTimeout(timer)
  }, [copyState])

  const meals = plan.entries.map((entry) => ({
    entry,
    recipe: entry.recipeId === null ? undefined : recipesById.get(entry.recipeId),
  }))

  function toggle(key: string) {
    setHave((current) => {
      const next = new Set(current)
      if (!next.delete(key)) next.add(key)
      return next
    })
  }

  // One item per line, so pasting into Reminders makes one reminder each.
  async function copyList() {
    const lines = meals.flatMap(({ entry, recipe }) => {
      if (recipe) {
        return recipe.ingredients.filter((line, i) => groupHeading(line) === null && !have.has(lineKey(entry, i)))
      }
      return entry.url ? [`${entry.title}: ${entry.url}`] : []
    })
    try {
      await navigator.clipboard.writeText(lines.join('\n'))
      setCopyState('copied')
    } catch {
      setCopyState('failed') // no clipboard access (e.g. plain http on another device)
    }
  }

  return (
    <article className="plan-ingredients">
      <title>{`Ingredients · ${formatPlanRange(plan)} · Recipes`}</title>
      <Link to={`/plans/${plan.id}`} className="back-link">
        ← Back to plan
      </Link>

      <header className="recipe-header">
        <div>
          <h1>Ingredients</h1>
          <p className="recipe-meta">
            {formatPlanRange(plan)} · {meals.length} {meals.length === 1 ? 'meal' : 'meals'}
          </p>
        </div>
        {meals.length > 0 && (
          <button type="button" className="button primary" onClick={copyList}>
            {copyState === 'copied' ? 'Copied ✓' : 'Copy list'}
          </button>
        )}
      </header>

      {copyState === 'failed' && (
        <p className="form-error">Copying isn't allowed here. Select the text and copy it by hand instead.</p>
      )}

      {meals.length === 0 ? (
        <div className="empty">
          <h2>Nothing planned yet</h2>
          <p>Add meals to the plan first.</p>
          <Link to={`/plans/${plan.id}`} className="button">
            Back to plan
          </Link>
        </div>
      ) : (
        <>
          <p className="hint ingredients-hint">
            Tick what you already have. <strong>Copy list</strong> copies the rest, one item per line, ready to paste
            into Reminders.
          </p>
          <div className="ingredient-meals">
            {meals.map(({ entry, recipe }) => (
              <MealIngredients key={entry.id} entry={entry} recipe={recipe} startDate={plan.startDate} have={have} onToggle={toggle} />
            ))}
          </div>
        </>
      )}
    </article>
  )
}

type MealIngredientsProps = {
  entry: PlanEntry
  recipe: Recipe | undefined
  startDate: string
  have: ReadonlySet<string>
  onToggle: (key: string) => void
}

function MealIngredients({ entry, recipe, startDate, have, onToggle }: MealIngredientsProps) {
  const portionsDiffer = recipe?.servings != null && recipe.servings !== entry.portions

  return (
    <section className="ingredient-meal">
      <h2>
        {recipe ? <Link to={`/recipes/${recipe.id}`}>{entry.title}</Link> : entry.title}
      </h2>
      <p className="ingredient-meal-when">
        {formatDay(addDays(startDate, entry.dayIndex))} · {entry.slot.toLowerCase()}
      </p>

      {recipe ? (
        <>
          {portionsDiffer && (
            <p className="hint">
              Planned {entry.portions} {entry.portions === 1 ? 'portion' : 'portions'}; the recipe makes {recipe.servings}.
            </p>
          )}
          <ul className="ingredients">
            {recipe.ingredients.map((line, i) => {
              const group = groupHeading(line)
              const key = lineKey(entry, i)
              return group !== null ? (
                <li key={key} className="ingredient-group">
                  <h3>{group}</h3>
                </li>
              ) : (
                <li key={key}>
                  <label>
                    <input type="checkbox" checked={have.has(key)} onChange={() => onToggle(key)} />
                    <span>{line}</span>
                  </label>
                </li>
              )
            })}
          </ul>
        </>
      ) : entry.url ? (
        <div className="ingredient-link-row">
          <a href={entry.url} target="_blank" rel="noreferrer" className="ingredient-link">
            {hostname(entry.url)} ↗
          </a>
          <Link to={`/recipes/new?${new URLSearchParams({ url: entry.url })}`} className="button small">
            Import to my recipes
          </Link>
        </div>
      ) : (
        <p className="muted">No recipe: add what you need yourself.</p>
      )}
    </section>
  )
}

function lineKey(entry: PlanEntry, index: number) {
  return `${entry.id}:${index}`
}

function hostname(url: string) {
  try {
    return new URL(url).hostname.replace(/^www\./, '')
  } catch {
    return url
  }
}
