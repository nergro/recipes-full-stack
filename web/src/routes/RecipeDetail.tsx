import { Form, Link, useLoaderData, useNavigation } from 'react-router'
import type { recipeLoader } from '../data.ts'
import { formatDate, timeAgo } from '../format.ts'

export default function RecipeDetail() {
  const { recipe } = useLoaderData<typeof recipeLoader>()
  const navigation = useNavigation()
  const deleting = navigation.state !== 'idle' && navigation.formData !== undefined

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
          </p>
        </div>

        <div className="row">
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

// A line ending with ":" ("For the sauce:") starts a subsection, not an ingredient.
// Only a colon at the end counts, so "Flour: 200 g" stays a normal ingredient.
function groupHeading(line: string): string | null {
  const text = line.trim()
  return text.length > 1 && text.endsWith(':') ? text.slice(0, -1).trim() : null
}
