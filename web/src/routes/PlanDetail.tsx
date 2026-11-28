import { Children, useCallback, useEffect, useState, type ReactNode } from 'react'
import { Form, Link, useFetcher, useLoaderData, useNavigation, useSubmit } from 'react-router'
import { MAX_NOTE_LENGTH, MAX_PLAN_DAYS, type MealSlot, type Plan, type PlanEntry } from '../api.ts'
import { useConfirm } from '../components/useConfirm.tsx'
import { CheckIcon, CloseIcon, PencilIcon, SparkleIcon, SwapIcon } from '../components/Icons.tsx'
import EntryDialog, { type EntryTarget } from '../components/EntryDialog.tsx'
import PhotoPlaceholder from '../components/PhotoPlaceholder.tsx'
import RecipeIdeas from '../components/RecipeIdeas.tsx'
import { addDays, describeMeal, formatDay, formatPlanRange, leftoversOf, planDays, type PlanDay } from '../plan.ts'
import type { PlanActionData, planLoader } from '../planData.ts'

export default function PlanDetail() {
  const { plan, recipes, today } = useLoaderData<typeof planLoader>()
  const [target, setTarget] = useState<EntryTarget | null>(null)
  const [editingDates, setEditingDates] = useState(false)
  const closeDialog = useCallback(() => setTarget(null), [])

  // Suggesting and swapping is for planning. Once the plan has started it's settled, so
  // suggestions nobody kept show as normal meals (without Swap / Keep).
  const planning = plan.startDate > today
  const days = planDays(planning ? plan : { ...plan, entries: plan.entries.map((e) => ({ ...e, suggested: false })) })
  const dinners = plan.entries.filter((e) => e.slot === 'Dinner').length

  return (
    <article className="plan-page">
      <title>{`${formatPlanRange(plan)} · Recipes`}</title>
      <Link to="/plans" className="back-link">
        ← All plans
      </Link>

      <header className="recipe-header plan-header">
        <div>
          <h1>{formatPlanRange(plan)}</h1>
          <p className="recipe-meta">
            {plan.days} days · {dinners} {dinners === 1 ? 'dinner' : 'dinners'} planned
          </p>
        </div>
        <div className="row">
          <Link to={`/plans/${plan.id}/ingredients`} className="button primary">
            Ingredients
          </Link>
        </div>
      </header>

      {planning && (
        <>
          <SuggestPanel plan={plan} />
          <RecipeIdeas plan={plan} days={days} today={today} />
        </>
      )}

      <ol className="plan-days">
        {days.map((day) => (
          <DayCard
            key={day.index}
            startDate={plan.startDate}
            day={day}
            isToday={day.date === today}
            isPast={day.date < today}
            onAdd={(slot) => setTarget({ dayIndex: day.index, slot })}
            onEdit={(entry) => setTarget({ entry, dayIndex: entry.dayIndex, slot: entry.slot })}
          />
        ))}
      </ol>

      {/* Things done rarely, out of the way at the bottom. */}
      <footer className="plan-footer">
        {editingDates && <PlanDatesForm plan={plan} onDone={() => setEditingDates(false)} />}
        <div className="plan-footer-actions">
          <div className="row">
            <button type="button" className="button" onClick={() => setEditingDates((v) => !v)} aria-expanded={editingDates}>
              Change dates
            </button>
            <Link to={`/plans?copyFrom=${plan.id}`} className="button" title="Start a new plan with these meals">
              Reuse
            </Link>
          </div>
          <DeletePlanButton plan={plan} />
        </div>
      </footer>

      {target && (
        <EntryDialog
          key={target.entry ? `entry-${target.entry.id}` : `new-${target.dayIndex}-${target.slot}`}
          startDate={plan.startDate}
          days={days}
          recipes={recipes}
          target={target}
          action={`/plans/${plan.id}`}
          onClose={closeDialog}
        />
      )}
    </article>
  )
}

// One click fills the empty dinners; then swap or keep each suggestion.
// The plan's forms post to /plans/:id, not to the page's own address, so they also work
// when the page is shown at /plan (which has no action of its own).
function usePlanAction() {
  const { plan } = useLoaderData<typeof planLoader>()
  return `/plans/${plan.id}`
}

function SuggestPanel({ plan }: { plan: Plan }) {
  const action = usePlanAction()
  const fetcher = useFetcher<PlanActionData>()
  const busy = fetcher.state !== 'idle'
  const intent = busy ? fetcher.formData?.get('intent') : null
  const suggestedCount = plan.entries.filter((e) => e.suggested).length
  // The last Suggest's outcome, until you start keeping meals (then the count no longer matches).
  const last = fetcher.state === 'idle' && fetcher.data?.ok ? fetcher.data.suggested : undefined
  const result = last && last.added === suggestedCount ? last : undefined
  const error = fetcher.state === 'idle' && fetcher.data && !fetcher.data.ok ? Object.values(fetcher.data.errors)[0] : null

  return (
    <section className="panel suggest-panel" aria-labelledby="suggest-title">
      <div className="suggest-text">
        <h2 id="suggest-title">
          {suggestedCount > 0
            ? `${suggestedCount} suggested ${suggestedCount === 1 ? 'dinner' : 'dinners'}`
            : 'Fill the empty dinners'}
        </h2>
        <p className="hint">
          {suggestedCount > 0
            ? 'Swap the ones you don’t fancy, then keep the rest. Suggest again replaces every dinner you haven’t kept.'
            : 'Picks recipes you haven’t cooked in the last 3 weeks, with different meats and leftovers for the next day’s lunch. Dinners with a note are left for you.'}
        </p>
        {result && (
          <p className="suggest-result" role="status">
            {resultMessage(result)}
          </p>
        )}
        {error && <p className="field-error">{error}</p>}
      </div>
      <fetcher.Form method="post" action={action} className="row suggest-buttons">
        {suggestedCount > 0 && (
          <button type="submit" name="intent" value="keep-all" className="button" disabled={busy}>
            <CheckIcon /> {intent === 'keep-all' ? 'Keeping…' : 'Keep all'}
          </button>
        )}
        <button type="submit" name="intent" value="suggest" className="button primary" disabled={busy}>
          <SparkleIcon /> {intent === 'suggest' ? 'Suggesting…' : suggestedCount > 0 ? 'Suggest again' : 'Suggest dinners'}
        </button>
      </fetcher.Form>
    </section>
  )
}

function resultMessage({ added, unfilled }: { added: number; unfilled: number }) {
  if (added === 0 && unfilled === 0) return 'Every dinner already has a meal, leftovers or a note.'
  const parts = []
  if (added > 0) parts.push(`Suggested ${added} ${added === 1 ? 'dinner' : 'dinners'}.`)
  if (unfilled > 0) parts.push(`Not enough recipes for ${unfilled} more: add those yourself.`)
  return parts.join(' ')
}

type DayCardProps = {
  startDate: string
  day: PlanDay
  isToday: boolean
  isPast: boolean
  onAdd: (slot: MealSlot) => void
  onEdit: (entry: PlanEntry) => void
}

function DayCard({ startDate, day, isToday, isPast, onAdd, onEdit }: DayCardProps) {
  const leftoverRows = (slot: MealSlot) =>
    day.leftovers[slot].map((e) => (
      <li key={`leftover-${e.id}`} className="entry leftover">
        <span className="entry-thumb leftover-icon" aria-hidden="true">
          ↩
        </span>
        <div className="entry-body">
          <EntryTitle entry={e} />
          <p className="entry-meta">
            Leftovers from {describeMeal(e, { dayIndex: day.index, slot }, startDate)}
          </p>
        </div>
      </li>
    ))

  return (
    <li className={['plan-day', isToday && 'today', isPast && 'past'].filter(Boolean).join(' ')}>
      <h2 className="plan-day-heading">
        {formatDay(day.date)}
        <span className="plan-day-number">Day {day.index + 1}</span>
        {isToday && <span className="servings">Today</span>}
      </h2>

      {(['Lunch', 'Dinner'] as const).map((slot) => (
        <MealRow
          key={slot}
          slot={slot}
          dayIndex={day.index}
          note={day.notes[slot]}
          startDate={startDate}
          entries={slot === 'Lunch' ? day.lunch : day.dinner}
          onAdd={() => onAdd(slot)}
          onEdit={onEdit}
        >
          {leftoverRows(slot)}
        </MealRow>
      ))}
    </li>
  )
}

type MealRowProps = {
  slot: MealSlot
  dayIndex: number
  note: string | null
  startDate: string
  entries: PlanEntry[]
  onAdd: () => void
  onEdit: (entry: PlanEntry) => void
  children?: ReactNode
}

function MealRow({ slot, dayIndex, note, startDate, entries, onAdd, onEdit, children }: MealRowProps) {
  const action = usePlanAction()
  const label = slot.toLowerCase()
  const [editingNote, setEditingNote] = useState(false)
  // Lives here, not in the note form, so the saved text shows right away while the form is gone.
  const noteFetcher = useFetcher<PlanActionData>()
  const pendingText = noteFetcher.formData?.get('text')
  const shownNote = typeof pendingText === 'string' ? pendingText.trim() || null : note
  const noteError = noteFetcher.data && !noteFetcher.data.ok ? Object.values(noteFetcher.data.errors)[0] : null
  const [confirm, confirmDialog] = useConfirm()

  return (
    <div className="meal-row">
      <div className="meal-row-head">
        <h3 className="meal-label">{slot}</h3>
        {!shownNote && !editingNote && (
          <button type="button" className="add-meal" onClick={() => setEditingNote(true)} aria-label={`Add a note to ${label}`}>
            + Note
          </button>
        )}
        <button type="button" className="add-meal" onClick={onAdd} aria-label={`Add ${label}`}>
          + Add
        </button>
      </div>

      {editingNote ? (
        <noteFetcher.Form
          method="post" action={action}
          className="note-form"
          onSubmit={() => setEditingNote(false)}
          onKeyDown={(e) => e.key === 'Escape' && setEditingNote(false)}
        >
          <input type="hidden" name="intent" value="save-note" />
          <input type="hidden" name="dayIndex" value={dayIndex} />
          <input type="hidden" name="slot" value={slot} />
          <input
            name="text"
            defaultValue={shownNote ?? ''}
            maxLength={MAX_NOTE_LENGTH}
            placeholder="Eating alone, busy, guests…"
            aria-label={`Note for ${label}`}
            autoFocus
          />
          <button type="submit" className="button primary small">
            Save
          </button>
          <button type="button" className="button ghost small" onClick={() => setEditingNote(false)}>
            Cancel
          </button>
        </noteFetcher.Form>
      ) : (
        shownNote && (
          <div className="meal-note">
            <button type="button" className="meal-note-text" onClick={() => setEditingNote(true)} title="Edit note">
              {shownNote}
            </button>
            <button
              type="button"
              className="icon-button small"
              onClick={() => setEditingNote(true)}
              aria-label={`Edit note for ${label}`}
              title="Edit note"
            >
              <PencilIcon size={16} />
            </button>
            <noteFetcher.Form
              method="post" action={action}
              onSubmit={async (e) => {
                e.preventDefault()
                const form = e.currentTarget
                const confirmed = await confirm({
                  title: 'Remove this note?',
                  message: (
                    <>
                      <blockquote>{shownNote}</blockquote>
                      <p>
                        From {label} on {formatDay(addDays(startDate, dayIndex))}.
                      </p>
                    </>
                  ),
                  confirmLabel: 'Remove note',
                })
                if (confirmed) noteFetcher.submit(form, { method: 'post', action })
              }}
            >
              <input type="hidden" name="intent" value="save-note" />
              <input type="hidden" name="dayIndex" value={dayIndex} />
              <input type="hidden" name="slot" value={slot} />
              <input type="hidden" name="text" value="" />
              <button type="submit" className="icon-button small" aria-label={`Remove note from ${label}`} title="Remove note">
                <CloseIcon size={16} />
              </button>
            </noteFetcher.Form>
          </div>
        )
      )}
      {noteError && <p className="field-error">{noteError}</p>}
      {confirmDialog}

      {(entries.length > 0 || Children.count(children) > 0) && (
        <ul className="meal-entries">
          {entries.map((e) => (
            <EntryRow key={e.id} entry={e} startDate={startDate} onEdit={() => onEdit(e)} />
          ))}
          {children}
        </ul>
      )}
    </div>
  )
}

function EntryRow({ entry, startDate, onEdit }: { entry: PlanEntry; startDate: string; onEdit: () => void }) {
  const action = usePlanAction()
  const fetcher = useFetcher<PlanActionData>()
  const leftovers = leftoversOf(entry)
  const [confirm, confirmDialog] = useConfirm()
  // Hide right away while the delete runs; it comes back if the delete fails.
  if (fetcher.state !== 'idle') return null

  return (
    <li className={entry.suggested ? 'entry suggested' : 'entry'}>
      <span className="entry-thumb">
        {entry.photoUrl ? <img src={entry.photoUrl} alt="" loading="lazy" /> : <PhotoPlaceholder title={entry.title} />}
      </span>
      <div className="entry-body">
        <EntryTitle entry={entry} />
        <p className="entry-meta">
          {entry.portions} {entry.portions === 1 ? 'portion' : 'portions'}
          {leftovers && ` · leftovers for ${describeMeal(leftovers, entry, startDate)}`}
        </p>
      </div>
      <div className="entry-actions">
        <button type="button" className="icon-button" onClick={onEdit} aria-label={`Edit ${entry.title}`} title="Edit">
          <PencilIcon />
        </button>
        <fetcher.Form
          method="post" action={action}
          onSubmit={async (e) => {
            e.preventDefault()
            const form = e.currentTarget
            const confirmed = await confirm({
              title: 'Remove this meal?',
              message: (
                <p>
                  <strong>{entry.title}</strong> will be removed from {entry.slot.toLowerCase()} on{' '}
                  {formatDay(addDays(startDate, entry.dayIndex))}
                  {leftovers ? `, with its leftovers for ${describeMeal(leftovers, entry, startDate)}.` : '.'}
                </p>
              ),
              confirmLabel: 'Remove meal',
            })
            if (confirmed) fetcher.submit(form, { method: 'post', action })
          }}
        >
          <input type="hidden" name="intent" value="delete-entry" />
          <input type="hidden" name="entryId" value={entry.id} />
          <button type="submit" className="icon-button" aria-label={`Remove ${entry.title}`} title="Remove">
            <CloseIcon />
          </button>
        </fetcher.Form>
      </div>
      {entry.suggested && <SuggestionActions entry={entry} />}
      {confirmDialog}
    </li>
  )
}

// Under a suggested meal: swap it for another recipe, or keep it.
function SuggestionActions({ entry }: { entry: PlanEntry }) {
  const action = usePlanAction()
  const fetcher = useFetcher<PlanActionData>()
  const intent = fetcher.state !== 'idle' ? fetcher.formData?.get('intent') : null
  const error = fetcher.state === 'idle' && fetcher.data && !fetcher.data.ok ? Object.values(fetcher.data.errors)[0] : null

  return (
    <fetcher.Form method="post" action={action} className="suggestion-actions">
      <input type="hidden" name="entryId" value={entry.id} />
      <span className="suggestion-label">Suggested</span>
      <button type="submit" name="intent" value="reroll" className="suggestion-button" disabled={intent !== null}>
        <SwapIcon size={14} /> {intent === 'reroll' ? 'Swapping…' : 'Swap'}
      </button>
      <button type="submit" name="intent" value="keep-entry" className="suggestion-button" disabled={intent !== null}>
        <CheckIcon size={14} /> {intent === 'keep-entry' ? 'Keeping…' : 'Keep'}
      </button>
      {error && <span className="field-error">{error}</span>}
    </fetcher.Form>
  )
}

function EntryTitle({ entry }: { entry: PlanEntry }) {
  if (entry.recipeId !== null) {
    return (
      <Link to={`/recipes/${entry.recipeId}`} className="entry-title">
        {entry.title}
      </Link>
    )
  }
  if (entry.url) {
    return (
      <a href={entry.url} className="entry-title" target="_blank" rel="noreferrer">
        {entry.title} <span aria-label="(opens another site)">↗</span>
      </a>
    )
  }
  return <span className="entry-title">{entry.title}</span>
}

function PlanDatesForm({ plan, onDone }: { plan: Plan; onDone: () => void }) {
  const action = usePlanAction()
  const fetcher = useFetcher<PlanActionData>()
  const errors = fetcher.data && !fetcher.data.ok ? fetcher.data.errors : {}
  const saving = fetcher.state !== 'idle'

  useEffect(() => {
    if (fetcher.state === 'idle' && fetcher.data?.ok) onDone()
  }, [fetcher.state, fetcher.data, onDone])

  return (
    <fetcher.Form method="post" action={action} className="panel new-plan-form" noValidate>
      <input type="hidden" name="intent" value="update-plan" />
      <div className={errors.startDate ? 'field invalid' : 'field'}>
        <label htmlFor="plan-start">Starts</label>
        <input id="plan-start" name="startDate" type="date" defaultValue={plan.startDate} required />
        {errors.startDate && <p className="field-error">{errors.startDate}</p>}
      </div>
      <div className={errors.days ? 'field days invalid' : 'field days'}>
        <label htmlFor="plan-days">Days</label>
        <input id="plan-days" name="days" type="number" min={1} max={MAX_PLAN_DAYS} defaultValue={plan.days} required />
        {errors.days && <p className="field-error">{errors.days}</p>}
      </div>
      <button type="submit" className="button primary" disabled={saving}>
        {saving ? 'Saving…' : 'Save'}
      </button>
      <p className="hint new-plan-hint">Meals stay on their day number, so moving the start moves the whole plan.</p>
      {errors.form && <p className="form-error">{errors.form}</p>}
    </fetcher.Form>
  )
}

function DeletePlanButton({ plan }: { plan: Plan }) {
  const action = usePlanAction()
  const navigation = useNavigation()
  const submit = useSubmit()
  const deleting = navigation.state === 'submitting' && navigation.formData?.get('intent') === 'delete-plan'
  const [confirm, confirmDialog] = useConfirm()
  const meals = plan.entries.length

  return (
    <Form
      method="post" action={action}
      onSubmit={async (e) => {
        e.preventDefault()
        const form = e.currentTarget
        const confirmed = await confirm({
          title: 'Delete this plan?',
          message: (
            <p>
              <strong>{formatPlanRange(plan)}</strong>
              {meals > 0 || plan.notes.length > 0
                ? ` and everything in it (${meals} ${meals === 1 ? 'meal' : 'meals'}, ${plan.notes.length} ${plan.notes.length === 1 ? 'note' : 'notes'})`
                : ''}{' '}
              will be deleted. This can't be undone.
            </p>
          ),
          confirmLabel: 'Delete plan',
        })
        if (confirmed) submit(form, { method: 'post', action })
      }}
    >
      <input type="hidden" name="intent" value="delete-plan" />
      <button type="submit" className="button danger" disabled={deleting}>
        {deleting ? 'Deleting…' : 'Delete plan'}
      </button>
      {confirmDialog}
    </Form>
  )
}
