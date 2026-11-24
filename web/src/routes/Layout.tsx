import { Form, Link, Outlet, ScrollRestoration, useLoaderData, useLocation, useNavigation } from 'react-router'
import Logo from '../components/Logo.tsx'
import type { layoutLoader } from '../data.ts'

export default function Layout() {
  const { user } = useLoaderData<typeof layoutLoader>()
  const navigation = useNavigation()
  const busy = navigation.state !== 'idle'
  const onPlanPage = /^\/plans?(\/|$)/.test(useLocation().pathname)

  return (
    <>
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
            <Link to="/recipes/new" className="button primary" aria-label="New recipe">
              <span aria-hidden="true">+</span> New<span className="hide-small"> recipe</span>
            </Link>
            {/* A form, not a link: logging out changes state, so it's a POST (see logoutAction). */}
            <Form method="post" action="/logout">
              <button type="submit" className="button ghost" title={`Logged in as ${user.username}`}>
                Log out
              </button>
            </Form>
          </div>
        </div>
      </header>
      <main className="container">
        <Outlet />
      </main>
      <ScrollRestoration />
    </>
  )
}
