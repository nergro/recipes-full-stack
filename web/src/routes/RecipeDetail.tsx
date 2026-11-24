import { Form, Link, useFetcher, useLoaderData, useNavigation } from 'react-router'
import { StarIcon } from '../components/Icons.tsx'
import type { recipeLoader } from '../data.ts'
import { formatDate, timeAgo } from '../format.ts'
import { groupHeading } from '../ingredients.ts'

export default function RecipeDetail() {
  const { recipe } = useLoaderData<typeof recipeLoader>()
  const navigation = useNavigation()
  const deleting = navigation.state !== 'idle' && navigation.formData !== undefined
  const favouriteFetcher = useFetcher()
  // Show the new state straight away, while it saves.
  const pendingFavourite = favouriteFetcher.formData?.get('favourite')
  const favourite = pendingFavourite != null ? pendingFavourite === 'true' : recipe.favourite

  return (
    <article className="recipe">
      <title>{`${recipe.title} · Recipes`}</title>
      <Link to="/" className="back-link">
        ← All recipes
      </Link>

      {recipe.photoUrl && <img className="recipe-photo" src={recipe.photoUrl} alt={recipe.title} />}

      <header className="recipe-header">
        <div>
          <h1>{recipe.title}</h1>
          {recipe.tags.length > 0 && (
            <ul className="tag-list" aria-label="Tags">
              {recipe.tags.map((t) => (
                <li key={t}>
                  <Link to={`/?tag=${encodeURIComponent(t)}`} className="chip">
                    {t}
                  </Link>
                </li>
              ))}
            </ul>
          )}
          <p className="recipe-meta">
            Added {formatDate(recipe.createdAt)}
            {recipe.updatedAt !== recipe.createdAt && <> · Updated {timeAgo(recipe.updatedAt)}</>}
            {recipe.sourceUrl && (
              <>
                {' · '}
                <a href={recipe.sourceUrl} target="_blank" rel="noreferrer">
                  {sourceName(recipe.sourceUrl)} ↗
                </a>
              </>
            )}
          </p>
        </div>

        <div className="row">
          <favouriteFetcher.Form method="post">
            <input type="hidden" name="intent" value="favourite" />
            <input type="hidden" name="favourite" value={String(!favourite)} />
            <button
              type="submit"
              className={favourite ? 'button favourite-button on' : 'button favourite-button'}
              aria-pressed={favourite}
              title="Favourites are suggested more often in meal plans"
            >
              <StarIcon filled={favourite} /> {favourite ? 'Favourite' : 'Add to favourites'}
            </button>
          </favouriteFetcher.Form>
          <Link to="edit" className="button">
            Edit
          </Link>
          <Form
            method="post"
            onSubmit={(e) => {
              if (!window.confirm(`Delete “${recipe.title}”? This can't be undone.`)) e.preventDefault()
            }}
          >
            <button type="submit" className="button danger" disabled={deleting}>
              {deleting ? 'Deleting…' : 'Delete'}
            </button>
          </Form>
        </div>
      </header>

      <div className="recipe-columns">
        <section>
          <div className="section-heading">
            <h2>Ingredients</h2>
            {recipe.servings !== null && (
              <span className="servings">
                {recipe.servings} {recipe.servings === 1 ? 'serving' : 'servings'}
              </span>
            )}
          </div>
          {/* Checkboxes are just for ticking things off while cooking; nothing is saved. */}
          <ul className="ingredients">
            {recipe.ingredients.map((item, i) => {
              const group = groupHeading(item)
              return group !== null ? (
                <li key={`${i}-${item}`} className="ingredient-group">
                  <h3>{group}</h3>
                </li>
              ) : (
                <li key={`${i}-${item}`}>
                  <label>
                    <input type="checkbox" />
                    <span>{item}</span>
                  </label>
                </li>
              )
            })}
          </ul>
        </section>

        <section>
          <h2>Steps</h2>
          {recipe.steps.length > 0 ? (
            <ol className="steps">
              {recipe.steps.map((step, i) => (
                <li key={`${i}-${step}`}>{step}</li>
              ))}
            </ol>
          ) : (
            <p className="muted">
              No steps yet. <Link to="edit">Add some</Link>
            </p>
          )}
        </section>
      </div>
    </article>
  )
}

// "lamaistas.lt" for the source link.
function sourceName(url: string) {
  try {
    return new URL(url).hostname.replace(/^www\./, '')
  } catch {
    return 'Source'
  }
}
