import { Link, Outlet, ScrollRestoration, useNavigation } from 'react-router'
import Logo from '../components/Logo.tsx'

export default function Layout() {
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
          <Link to="/recipes/new" className="button primary">
            <span aria-hidden="true">+</span> New recipe
          </Link>
        </div>
      </header>
      <main className="container">
        <Outlet />
      </main>
      <ScrollRestoration />
    </>
  )
}
