import { Form, Link, useLoaderData, useNavigation } from 'react-router'
import RecipeForm from '../components/RecipeForm.tsx'
import type { newRecipeLoader } from '../data.ts'
import { formatDay } from '../plan.ts'

export default function NewRecipe() {
  const { tags, url, draft, importError, placement } = useLoaderData<typeof newRecipeLoader>()
  const backTo = placement ? `/plans/${placement.planId}` : '/'
  const navigation = useNavigation()
  const importing =
    navigation.state === 'loading' &&
    navigation.location.pathname === '/recipes/new' &&
    new URLSearchParams(navigation.location.search).has('url')

  return (
    <div className="form-page">
      <title>New recipe · Recipes</title>
      <Link to={backTo} className="back-link">
        {placement ? '← Back to plan' : '← All recipes'}
      </Link>
      <h1>New recipe</h1>

      {placement && (
        <p className="placement-banner" role="status">
          Once you create it, it goes into <strong>dinner on {formatDay(placement.date)}</strong>, and you're back on
          the plan.
        </p>
      )}

      {/* A GET form: the link goes into the address (/recipes/new?url=…) and the loader imports it. */}
      <Form method="get" className="panel import-panel">
        {placement && (
          <>
            <input type="hidden" name="planId" value={placement.planId} />
            <input type="hidden" name="day" value={placement.dayIndex} />
          </>
        )}
        <label htmlFor="import-url">Import from a link</label>
        <div className="import-row">
          <input
            id="import-url"
            name="url"
            type="url"
            inputMode="url"
            defaultValue={url}
            placeholder="https://www.lamaistas.lt/receptas/…"
            required
            aria-invalid={importError ? true : undefined}
            aria-describedby="import-hint"
          />
          <button type="submit" className="button" disabled={importing}>
            {importing ? 'Importing…' : 'Import'}
          </button>
        </div>
        {importError ? (
          <p id="import-hint" className="field-error" role="alert">
            {importError}
          </p>
        ) : draft ? (
          <p id="import-hint" className="import-success" role="status">
            Imported from {hostname(draft.sourceUrl)}. Check everything below, then create the recipe.
          </p>
        ) : (
          <p id="import-hint" className="hint">
            Works with sites that publish recipe data, like lamaistas.lt. Nothing is saved until you create the recipe.
          </p>
        )}
      </Form>

      {/* key: a new import starts a fresh form with its values. */}
      <RecipeForm
        key={draft?.sourceUrl ?? 'empty'}
        draft={draft}
        allTags={tags}
        cancelTo={backTo}
        hiddenFields={placement ? { planId: String(placement.planId), dayIndex: String(placement.dayIndex) } : undefined}
      />
    </div>
  )
}

function hostname(url: string) {
  try {
    return new URL(url).hostname.replace(/^www\./, '')
  } catch {
    return url
  }
}
