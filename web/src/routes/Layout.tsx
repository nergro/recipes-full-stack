import { Form, Link, Outlet, ScrollRestoration, useLoaderData, useNavigation } from 'react-router'
import Logo from '../components/Logo.tsx'
import type { layoutLoader } from '../data.ts'

export default function Layout() {
  const { user } = useLoaderData<typeof layoutLoader>()
  const navigation = useNavigation()
  const busy = navigation.state !== 'idle'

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
            <Link to="/recipes/new" className="button primary">
              <span aria-hidden="true">+</span> New recipe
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
