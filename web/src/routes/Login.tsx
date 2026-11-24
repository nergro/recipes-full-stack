import { useEffect, useRef } from 'react'
import { Form, useActionData, useLoaderData, useNavigation } from 'react-router'
import Logo from '../components/Logo.tsx'
import type { LoginActionData, loginLoader } from '../data.ts'

export default function Login() {
  const { redirectTo } = useLoaderData<typeof loginLoader>()
  const actionData = useActionData<LoginActionData>()
  const navigation = useNavigation()
  const busy = navigation.state !== 'idle' && navigation.formData !== undefined
  const passwordRef = useRef<HTMLInputElement>(null)

  // After a failed attempt, clear the password and put the cursor back in it.
  useEffect(() => {
    if (actionData && passwordRef.current) {
      passwordRef.current.value = ''
      passwordRef.current.focus()
    }
  }, [actionData])

  return (
    <main className="login-page">
      <title>Log in · Recipes</title>
      <div className="login-panel">
        <div className="brand login-brand">
          <Logo />
          Recipes
        </div>
        <h1>Log in</h1>

        {/* autoComplete values let password managers fill the form and offer to save it. */}
        <Form method="post" replace className="login-form">
          <input type="hidden" name="redirectTo" value={redirectTo} />

          {actionData?.error && (
            <p className="form-error" role="alert">
              {actionData.error}
            </p>
          )}

          <div className="field">
            <label htmlFor="username">Username</label>
            <input
              id="username"
              name="username"
              defaultValue={actionData?.username}
              autoComplete="username"
              autoCapitalize="none"
              spellCheck={false}
              required
              autoFocus
            />
          </div>

          <div className="field">
            <label htmlFor="password">Password</label>
            <input
              ref={passwordRef}
              id="password"
              name="password"
              type="password"
              autoComplete="current-password"
              required
            />
          </div>

          <button type="submit" className="button primary" disabled={busy}>
            {busy ? 'Logging in…' : 'Log in'}
          </button>
        </Form>
      </div>
    </main>
  )
}
