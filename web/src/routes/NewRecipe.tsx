import { Form, Link, useLoaderData, useNavigation } from 'react-router'
import RecipeForm from '../components/RecipeForm.tsx'
import type { newRecipeLoader } from '../data.ts'

export default function NewRecipe() {
  const { tags, url, draft, importError } = useLoaderData<typeof newRecipeLoader>()
  const navigation = useNavigation()
  const importing =
    navigation.state === 'loading' &&
    navigation.location.pathname === '/recipes/new' &&
    new URLSearchParams(navigation.location.search).has('url')

  return (
    <div className="form-page">
      <title>New recipe · Recipes</title>
      <Link to="/" className="back-link">
        ← All recipes
      </Link>
      <h1>New recipe</h1>

      {/* A GET form: the link goes into the address (/recipes/new?url=…) and the loader imports it. */}
      <Form method="get" className="panel import-panel">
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
      <RecipeForm key={draft?.sourceUrl ?? 'empty'} draft={draft} allTags={tags} cancelTo="/" />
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
