import { isRouteErrorResponse, Link, useRouteError } from 'react-router'
import { ApiError } from '../api.ts'

export default function ErrorPage() {
  const error = useRouteError()
  const { title, message } = describe(error)

  return (
    <div className="error-page">
      <title>{`${title} · Recipes`}</title>
      <h1>{title}</h1>
      <p>{message}</p>
      <div className="row">
        <Link to="/" className="button primary">
          All recipes
        </Link>
        <button type="button" className="button" onClick={() => window.location.reload()}>
          Try again
        </button>
      </div>
    </div>
  )
}

function describe(error: unknown): { title: string; message: string } {
  if (isRouteErrorResponse(error) && error.status === 404) {
    return { title: typeof error.data === 'string' ? error.data : 'Not found', message: 'It may have been deleted, or the link is wrong.' }
  }
  if (isRouteErrorResponse(error)) {
    return { title: `Error ${error.status}`, message: error.statusText || 'Something went wrong.' }
  }
  if (error instanceof ApiError) {
    return { title: 'Server error', message: `The API answered with ${error.status}: ${error.message}` }
  }
  if (error instanceof TypeError) {
    // fetch() throws TypeError when the server can't be reached at all.
    return { title: "Can't reach the server", message: 'Check that the API is running, then try again.' }
  }
  return { title: 'Something went wrong', message: error instanceof Error ? error.message : 'Unknown error.' }
}
