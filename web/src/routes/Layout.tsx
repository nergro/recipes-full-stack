import { Form, Link, Outlet, ScrollRestoration, useLoaderData, useLocation, useNavigation } from 'react-router'
import Logo from '../components/Logo.tsx'
import type { layoutLoader } from '../data.ts'

export default function Layout() {
  const { user } = useLoaderData<typeof layoutLoader>()
  const navigation = useNavigation()
  const busy = navigation.state !== 'idle'
  const onPlanPage = /^\/plans?(\/|$)/.test(useLocation().pathname)

  return (
    <div className="app-shell">
      <div className={busy ? 'progress active' : 'progress'} aria-hidden="true" />
      <header className="site-header">
        <div className="container site-header-inner">
          <Link to="/" className="brand">
            <Logo />
            Recipes
          </Link>
          <div className="header-actions">
            <Link
              to="/plan"
              className={onPlanPage ? 'button ghost nav-active' : 'button ghost'}
              aria-current={onPlanPage ? 'page' : undefined}
            >
              Plan
            </Link>
            <Link to="/recipes/new" className="button primary">
              <span aria-hidden="true">+</span> New recipe
            </Link>
          </div>
        </div>
      </header>
      <main className="container">
        <Outlet />
      </main>
      <footer className="site-footer">
        <div className="container site-footer-inner">
          <span>
            Logged in as <strong>{user.username}</strong>
          </span>
          {/* A form, not a link: logging out changes state, so it's a POST (see logoutAction). */}
          <Form method="post" action="/logout">
            <button type="submit" className="button ghost small">
              Log out
            </button>
          </Form>
        </div>
      </footer>
      <ScrollRestoration />
    </div>
  )
}
