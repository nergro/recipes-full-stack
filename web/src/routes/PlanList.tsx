import { useState } from 'react'
import { Form, Link, useActionData, useLoaderData, useNavigation } from 'react-router'
import { MAX_PLAN_DAYS } from '../api.ts'
import { DEFAULT_PLAN_DAYS, formatPlanRange, planStatus } from '../plan.ts'
import type { newPlanAction, planListLoader } from '../planData.ts'

const statusLabel = { current: 'This week', upcoming: 'Upcoming', past: '' }

export default function PlanList() {
  const { plans, today, suggestedStart, copyFromPlanId } = useLoaderData<typeof planListLoader>()
  const result = useActionData<typeof newPlanAction>()
  const errors = result && !result.ok ? result.errors : {}
  const navigation = useNavigation()
  const creating = navigation.state === 'submitting'

  // Only plans with meals are worth copying.
  const copyable = plans.filter((p) => p.entryCount > 0)
  const [copyFrom, setCopyFrom] = useState(copyFromPlanId)
  const source = copyable.find((p) => p.id === copyFrom)
  const [days, setDays] = useState(String(source?.days ?? DEFAULT_PLAN_DAYS))

  function chooseSource(id: number | null) {
    setCopyFrom(id)
    const next = copyable.find((p) => p.id === id)
    if (next) setDays(String(next.days)) // same length as the copied plan
  }

  const cutOff = source && Number(days) < source.days

  return (
    <div className="plans-page">
      <title>Meal plans · Recipes</title>
      <h1>Meal plans</h1>

      <section className="panel">
        <h2>New plan</h2>
        <p className="hint">Start on your shopping day. Meals are planned per day, not per weekday.</p>
        <Form method="post" className="new-plan-form" noValidate>
          {copyable.length > 0 && (
            <div className={errors.copyFromPlanId ? 'field copy-from invalid' : 'field copy-from'}>
              <label htmlFor="copyFromPlanId">Start from</label>
              <select
                id="copyFromPlanId"
                name="copyFromPlanId"
                value={copyFrom ?? ''}
                onChange={(e) => chooseSource(Number(e.currentTarget.value) || null)}
              >
                <option value="">Empty plan</option>
                {copyable.map((p) => (
                  <option key={p.id} value={p.id}>
                    Copy of {formatPlanRange(p)} ({p.entryCount} {p.entryCount === 1 ? 'meal' : 'meals'})
                  </option>
                ))}
              </select>
              {errors.copyFromPlanId && <p className="field-error">{errors.copyFromPlanId}</p>}
            </div>
          )}
          <div className={errors.startDate ? 'field invalid' : 'field'}>
            <label htmlFor="startDate">Starts</label>
            <input id="startDate" name="startDate" type="date" defaultValue={suggestedStart} required />
            {errors.startDate && <p className="field-error">{errors.startDate}</p>}
          </div>
          <div className={errors.days ? 'field days invalid' : 'field days'}>
            <label htmlFor="days">Days</label>
            <input
              id="days"
              name="days"
              type="number"
              min={1}
              max={MAX_PLAN_DAYS}
              value={days}
              onChange={(e) => setDays(e.currentTarget.value)}
              required
            />
            {errors.days && <p className="field-error">{errors.days}</p>}
          </div>
          <button type="submit" className="button primary" disabled={creating}>
            {creating ? 'Creating…' : source ? 'Create copy' : 'Create plan'}
          </button>
          {source && (
            <p className="hint new-plan-hint">
              Copies {source.meals.join(', ')}, with leftovers and notes, to the same day numbers (day 1 → day 1).
              You can change anything afterwards.
              {cutOff && <strong> Days after day {days} won't be copied.</strong>}
            </p>
          )}
        </Form>
        {errors.form && <p className="form-error">{errors.form}</p>}
      </section>

      {plans.length > 0 && (
        <ul className="plan-list">
          {plans.map((p) => {
            const status = planStatus(p, today)
            return (
              <li key={p.id}>
                <Link to={`/plans/${p.id}`} className={`plan-link ${status}`}>
                  <span className="plan-link-range">{formatPlanRange(p)}</span>
                  <span className="plan-link-meta">
                    {p.days} days · {p.entryCount} {p.entryCount === 1 ? 'meal' : 'meals'}
                  </span>
                  {statusLabel[status] && <span className={`servings status-${status}`}>{statusLabel[status]}</span>}
                  {p.meals.length > 0 && <span className="plan-link-meals">{p.meals.join(' · ')}</span>}
                </Link>
              </li>
            )
          })}
        </ul>
      )}
    </div>
  )
}
