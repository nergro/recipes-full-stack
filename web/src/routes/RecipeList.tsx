import { useEffect, useRef } from 'react'
import { Link, useLoaderData, useNavigate, useNavigation } from 'react-router'
import PhotoPlaceholder from '../components/PhotoPlaceholder.tsx'
import type { recipeListLoader } from '../data.ts'
import { StarIcon } from '../components/Icons.tsx'

function listUrl(q: string, tag: string) {
  const params = new URLSearchParams()
  if (q) params.set('q', q)
  if (tag) params.set('tag', tag)
  return params.size > 0 ? `/?${params}` : '/'
}

export default function RecipeList() {
  const { recipes, tags, q, tag } = useLoaderData<typeof recipeListLoader>()
  const navigate = useNavigate()
  const navigation = useNavigation()
  const searchRef = useRef<HTMLInputElement>(null)
  const debounce = useRef<number | undefined>(undefined)

  // Keep the box in sync when the URL changes another way (back button, tag click, "Clear").
  useEffect(() => {
    const input = searchRef.current
    if (input && input.value.trim() !== q) input.value = q
  }, [q])

  useEffect(() => () => window.clearTimeout(debounce.current), [])

  function search(value: string) {
    window.clearTimeout(debounce.current)
    debounce.current = window.setTimeout(() => {
      // The first keystroke adds a history entry; the rest replace it, so Back leaves the search.
      navigate(listUrl(value.trim(), tag), { replace: q !== '' })
    }, 250)
  }

  const loading = navigation.state === 'loading' && navigation.location.pathname === '/'
  const filtered = q !== '' || tag !== ''

  return (
    <>
      <title>Recipes</title>
      <div className="list-toolbar">
        <form role="search" onSubmit={(e) => e.preventDefault()}>
          <label htmlFor="search" className="visually-hidden">
            Search recipes
          </label>
          <input
            ref={searchRef}
            id="search"
            type="search"
            className="search"
            placeholder="Search by title or ingredient"
            defaultValue={q}
            onChange={(e) => search(e.currentTarget.value)}
            autoComplete="off"
          />
        </form>

        {tags.length > 0 && (
          <nav className="tag-bar" aria-label="Filter by tag">
            {tags.map((t) => (
              <Link
                key={t.tag}
                to={listUrl(q, t.tag === tag ? '' : t.tag)}
                className={t.tag === tag ? 'chip active' : 'chip'}
                aria-current={t.tag === tag ? 'true' : undefined}
              >
                {t.tag} <span className="chip-count">{t.count}</span>
              </Link>
            ))}
          </nav>
        )}
      </div>

      {filtered && (
        <p className="result-summary">
          {recipes.length} {recipes.length === 1 ? 'recipe' : 'recipes'}
          {q && <> matching “{q}”</>}
          {tag && <> tagged <strong>{tag}</strong></>}
          {' · '}
          <Link to="/">Clear</Link>
        </p>
      )}

      {recipes.length === 0 ? (
        <div className="empty">
          {filtered ? (
            <>
              <h2>No recipes match</h2>
              <p>Try another word, or remove the tag filter.</p>
              <Link to="/" className="button">
                Show all recipes
              </Link>
            </>
          ) : (
            <>
              <h2>No recipes yet</h2>
              <p>Add the first one, with a photo if you have it.</p>
              <Link to="/recipes/new" className="button primary">
                Add a recipe
              </Link>
            </>
          )}
        </div>
      ) : (
        <ul className={loading ? 'card-grid stale' : 'card-grid'}>
          {recipes.map((r) => (
            <li key={r.id}>
              <Link to={`/recipes/${r.id}`} className="card">
                <div className="card-photo">
                  {r.photoUrl ? <img src={r.photoUrl} alt="" loading="lazy" /> : <PhotoPlaceholder title={r.title} />}
                  {r.favourite && (
                    <span className="card-favourite" role="img" aria-label="Favourite" title="Favourite">
                      <StarIcon filled size={16} />
                    </span>
                  )}
                </div>
                <div className="card-body">
                  <h2 className="card-title">{r.title}</h2>
                  {r.servings !== null && (
                    <p className="card-meta">
                      {r.servings} {r.servings === 1 ? 'serving' : 'servings'}
                    </p>
                  )}
                  {r.tags.length > 0 && (
                    <ul className="tag-list" aria-label="Tags">
                      {r.tags.map((t) => (
                        <li key={t} className="chip small">
                          {t}
                        </li>
                      ))}
                    </ul>
                  )}
                </div>
              </Link>
            </li>
          ))}
        </ul>
      )}
    </>
  )
}
