import { useEffect, useRef, useState } from 'react'
import { useFetcher, useNavigate } from 'react-router'
import type { Plan, RecipeIdea } from '../api.ts'
import { describeMeal, formatDay, type PlanDay } from '../plan.ts'
import type { planIdeasLoader } from '../planData.ts'
import PhotoPlaceholder from './PhotoPlaceholder.tsx'

// New recipes to try, from lamaistas.lt, in a row you swipe through. "Add to plan" picks a dinner,
// then opens the import form; creating the recipe puts it into that dinner.
export default function RecipeIdeas({ plan, days, today }: { plan: Plan; days: PlanDay[]; today: string }) {
  const fetcher = useFetcher<typeof planIdeasLoader>()
  const navigate = useNavigate()
  // The last ideas stay for this browser tab, so they're still here after importing one.
  const [stored] = useState(() => readStored(plan.id))
  const [choosing, setChoosing] = useState<RecipeIdea | null>(null)

  const loading = fetcher.state !== 'idle'
  const fetched = fetcher.data && 'ideas' in fetcher.data ? fetcher.data.ideas : null
  const error = !loading && fetcher.data && 'error' in fetcher.data ? fetcher.data.error : null
  const ideas = fetched ?? stored

  useEffect(() => {
    if (fetched) writeStored(plan.id, fetched)
  }, [fetched, plan.id])

  function choose(idea: RecipeIdea, dayIndex: number) {
    writeStored(plan.id, (ideas ?? []).filter((i) => i.url !== idea.url))
    const params = new URLSearchParams({ url: idea.url, planId: String(plan.id), day: String(dayIndex) })
    navigate(`/recipes/new?${params}`)
  }

  return (
    <section className="ideas" aria-labelledby="ideas-title">
      <div className="ideas-head">
        <div>
          <h2 id="ideas-title">New ideas</h2>
          <p className="hint">Dinners from lamaistas.lt that aren’t in your recipes yet. Tap one to read it.</p>
        </div>
        <button type="button" className="button" onClick={() => fetcher.load(`/plans/${plan.id}/ideas`)} disabled={loading}>
          {loading ? 'Fetching…' : ideas ? 'Fetch new ideas' : 'Fetch ideas'}
        </button>
      </div>

      {error && (
        <p className="field-error" role="alert">
          {error}
        </p>
      )}
      {ideas && ideas.length === 0 && !loading && <p className="muted">Nothing new this time. Try again.</p>}
      {ideas && ideas.length > 0 && (
        <ul className={loading ? 'ideas-slider stale' : 'ideas-slider'} aria-busy={loading}>
          {ideas.map((idea) => (
            <li key={idea.url} className="idea-card">
              <a href={idea.url} target="_blank" rel="noreferrer" className="idea-link">
                <span className="idea-photo">
                  {idea.imageUrl ? (
                    <img src={idea.imageUrl} alt="" loading="lazy" referrerPolicy="no-referrer" />
                  ) : (
                    <PhotoPlaceholder title={idea.title} />
                  )}
                </span>
                <span className="idea-title">{idea.title}</span>
              </a>
              <button type="button" className="button small" onClick={() => setChoosing(idea)}>
                Add to plan
              </button>
            </li>
          ))}
        </ul>
      )}

      {choosing && (
        <ChooseDinnerDialog
          idea={choosing}
          plan={plan}
          days={days}
          today={today}
          onChoose={(dayIndex) => choose(choosing, dayIndex)}
          onClose={() => setChoosing(null)}
        />
      )}
    </section>
  )
}

type DinnerChoice = { free: boolean; text: string }

// Free, a suggestion that would be replaced, or taken by a meal or by leftovers.
function dinnerChoice(day: PlanDay, startDate: string, isPast: boolean): DinnerChoice {
  if (isPast) return { free: false, text: 'Already past' }
  const kept = day.dinner.filter((e) => !e.suggested)
  if (kept.length > 0) return { free: false, text: kept.map((e) => e.title).join(', ') }
  const arriving = day.leftovers.Dinner[0]
  if (arriving) return { free: false, text: `Leftovers from ${describeMeal(arriving, { dayIndex: day.index, slot: 'Dinner' }, startDate)}` }
  if (day.dinner.length > 0) return { free: true, text: `Instead of ${day.dinner[0].title} (suggested)` }
  return { free: true, text: day.notes.Dinner ? `Free · note: ${day.notes.Dinner}` : 'Free' }
}

type DialogProps = {
  idea: RecipeIdea
  plan: Plan
  days: PlanDay[]
  today: string
  onChoose: (dayIndex: number) => void
  onClose: () => void
}

function ChooseDinnerDialog({ idea, plan, days, today, onChoose, onClose }: DialogProps) {
  const ref = useRef<HTMLDialogElement>(null)
  const titleRef = useRef<HTMLHeadingElement>(null)

  useEffect(() => {
    const dialog = ref.current
    if (dialog && !dialog.open) dialog.showModal()
    // Focus the title, not the first dinner: a focus ring there looks like it's already chosen.
    titleRef.current?.focus()
  }, [])

  return (
    <dialog
      ref={ref}
      className="confirm-dialog choose-dinner"
      aria-labelledby="choose-dinner-title"
      onClose={onClose}
      onClick={(e) => {
        if (e.target === e.currentTarget) ref.current?.close() // backdrop click
      }}
    >
      <div className="choose-dinner-body">
        <h2 id="choose-dinner-title" ref={titleRef} tabIndex={-1}>
          Which dinner?
        </h2>
        <p className="muted">{idea.title}</p>
        <ul className="dinner-choices">
          {days.map((day) => {
            const choice = dinnerChoice(day, plan.startDate, day.date < today)
            return (
              <li key={day.index}>
                <button type="button" className="dinner-choice" disabled={!choice.free} onClick={() => onChoose(day.index)}>
                  <strong>{formatDay(day.date)}</strong>
                  <span>{choice.text}</span>
                </button>
              </li>
            )
          })}
        </ul>
        <p className="hint">Next you check the imported recipe and create it. Then it’s added to that dinner.</p>
      </div>
      <div className="confirm-actions">
        <button type="button" className="button ghost" onClick={() => ref.current?.close()}>
          Cancel
        </button>
      </div>
    </dialog>
  )
}

// ---------- Kept for this tab (sessionStorage), so the ideas survive going to the import form and back ----------

function storageKey(planId: number) {
  return `recipe-ideas:${planId}`
}

function readStored(planId: number): RecipeIdea[] | null {
  try {
    const raw = sessionStorage.getItem(storageKey(planId))
    return raw ? (JSON.parse(raw) as RecipeIdea[]) : null
  } catch {
    return null
  }
}

function writeStored(planId: number, ideas: RecipeIdea[]) {
  try {
    sessionStorage.setItem(storageKey(planId), JSON.stringify(ideas))
  } catch {
    // Storage blocked or full: the ideas just won't be remembered.
  }
}
