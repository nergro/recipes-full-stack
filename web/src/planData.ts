// Loaders and actions for the meal plan pages (same pattern as data.ts).
import { data, redirect, type ActionFunctionArgs, type LoaderFunctionArgs } from 'react-router'
import * as api from './api.ts'
import { pickCurrentPlan, suggestedStartDate, todayIso } from './plan.ts'

/** Field name → message. Keys are camelCase versions of the C# names ("DayIndex" → "dayIndex"), plus "form". */
export type PlanFormErrors = Record<string, string>
export type PlanActionData = { ok: true; suggested?: api.SuggestResult } | { ok: false; errors: PlanFormErrors }

// ---------- Loaders ----------

// "/plan": the plan for this week, shown right there (no redirect), so the address stays "/plan"
// and a shared link or home-screen shortcut always opens whichever plan is current.
// With no current or upcoming plan, it goes to the list.
export async function currentPlanLoader({ request }: LoaderFunctionArgs) {
  const current = pickCurrentPlan(await api.listPlans(request.signal))
  if (!current) throw redirect('/plans')
  return loadPlanPage(current.id, request.signal)
}

// /plans?copyFrom=5 (the "Reuse" button on a plan) preselects that plan to copy from.
export async function planListLoader({ request }: LoaderFunctionArgs) {
  const plans = await api.listPlans(request.signal)
  const today = todayIso()
  const copyFrom = Number(new URL(request.url).searchParams.get('copyFrom'))
  const copyFromPlanId = plans.some((p) => p.id === copyFrom) ? copyFrom : null
  return { plans, today, suggestedStart: suggestedStartDate(plans, today), copyFromPlanId }
}

export async function planLoader({ params, request }: LoaderFunctionArgs) {
  const id = Number(params.id)
  if (!Number.isInteger(id) || id <= 0) throw planNotFound()
  return loadPlanPage(id, request.signal)
}

async function loadPlanPage(id: number, signal: AbortSignal) {
  try {
    const [plan, recipes] = await Promise.all([
      api.getPlan(id, signal),
      api.listRecipes({}, signal), // for the recipe picker
    ])
    return { plan, recipes, today: todayIso() }
  } catch (error) {
    if (error instanceof api.ApiError && error.status === 404) throw planNotFound()
    throw error
  }
}

// The plan plus the full recipe (with ingredients) of every app recipe in it.
// One request per distinct recipe; a plan has a handful, so no special endpoint is needed.
export async function planIngredientsLoader({ params, request }: LoaderFunctionArgs) {
  const id = Number(params.id)
  if (!Number.isInteger(id) || id <= 0) throw planNotFound()

  let plan: api.Plan
  try {
    plan = await api.getPlan(id, request.signal)
  } catch (error) {
    if (error instanceof api.ApiError && error.status === 404) throw planNotFound()
    throw error
  }

  const recipeIds = [...new Set(plan.entries.flatMap((e) => (e.recipeId === null ? [] : [e.recipeId])))]
  const recipes = await Promise.all(
    recipeIds.map((recipeId) =>
      api.getRecipe(recipeId, request.signal).catch((error) => {
        // Deleted between loading the plan and now: show that meal without ingredients.
        if (error instanceof api.ApiError && error.status === 404) return null
        throw error
      }),
    ),
  )
  const recipesById = new Map(recipes.flatMap((r) => (r ? [[r.id, r] as const] : [])))

  return { plan, recipesById }
}

// Loaded by the "Fetch ideas" button (a fetcher), never on its own. Each load is a new random handful.
export async function planIdeasLoader({ params, request }: LoaderFunctionArgs) {
  try {
    return { ideas: await api.getPlanIdeas(Number(params.id), request.signal) }
  } catch (error) {
    if (error instanceof api.ApiError && (error.status === 502 || error.status === 404)) {
      return { error: error.problem?.detail ?? error.problem?.title ?? 'Couldn’t load ideas.' }
    }
    throw error
  }
}

function planNotFound() {
  return data('Plan not found', { status: 404 })
}

// ---------- Actions ----------

export async function newPlanAction({ request }: ActionFunctionArgs): Promise<PlanActionData | Response> {
  const form = await request.formData()
  const input = readPlanInput(form)
  const errors = checkPlanInput(input)
  if (errors) return { ok: false, errors }

  const copyFromPlanId = Number(form.get('copyFromPlanId')) || null
  const plan = await call(() => api.createPlan({ ...input, copyFromPlanId }))
  if ('errors' in plan) return plan
  return redirect(`/plans/${plan.id}`)
}

// Every form on the plan page posts here; a hidden "intent" field says which one it is.
export async function planAction({ request, params }: ActionFunctionArgs): Promise<PlanActionData | Response> {
  const planId = Number(params.id)
  const form = await request.formData()
  const intent = String(form.get('intent'))
  const entryId = Number(form.get('entryId'))

  switch (intent) {
    case 'add-entry':
    case 'update-entry': {
      const input = readEntryInput(form)
      const errors = checkEntryInput(input, form.get('kind'))
      if (errors) return { ok: false, errors }
      const result = await call(() =>
        intent === 'add-entry' ? api.addPlanEntry(planId, input) : api.updatePlanEntry(planId, entryId, input),
      )
      return 'errors' in result ? result : { ok: true }
    }
    case 'delete-entry': {
      const result = await call(() => api.deletePlanEntry(planId, entryId))
      return result && 'errors' in result ? result : { ok: true }
    }
    case 'save-note': {
      const text = String(form.get('text') ?? '').trim()
      if (text.length > api.MAX_NOTE_LENGTH) {
        return { ok: false, errors: { text: `Keep the note under ${api.MAX_NOTE_LENGTH} characters.` } }
      }
      const slot: api.MealSlot = form.get('slot') === 'Lunch' ? 'Lunch' : 'Dinner'
      const result = await call(() => api.savePlanNote(planId, { dayIndex: Number(form.get('dayIndex')), slot, text }))
      return result && 'errors' in result ? result : { ok: true }
    }
    case 'suggest': {
      const result = await call(() => api.suggestMeals(planId))
      return 'errors' in result ? result : { ok: true, suggested: result }
    }
    case 'reroll': {
      const result = await call(() => api.rerollEntry(planId, entryId))
      return 'errors' in result ? result : { ok: true }
    }
    case 'keep-entry': {
      const result = await call(() => api.keepEntry(planId, entryId))
      return result && 'errors' in result ? result : { ok: true }
    }
    case 'keep-all': {
      const result = await call(() => api.keepAllEntries(planId))
      return result && 'errors' in result ? result : { ok: true }
    }
    case 'update-plan': {
      const input = readPlanInput(form)
      const errors = checkPlanInput(input)
      if (errors) return { ok: false, errors }
      const result = await call(() => api.updatePlan(planId, input))
      return 'errors' in result ? result : { ok: true }
    }
    case 'delete-plan':
      await api.deletePlan(planId)
      return redirect('/plans')
    default:
      throw new Error(`Unknown intent: ${intent}`)
  }
}

// ---------- Reading and checking forms ----------

function readPlanInput(form: FormData): api.PlanInput {
  return { startDate: String(form.get('startDate') ?? ''), days: Number(form.get('days')) }
}

function checkPlanInput(input: api.PlanInput): PlanFormErrors | null {
  const errors: PlanFormErrors = {}
  if (!/^\d{4}-\d{2}-\d{2}$/.test(input.startDate)) errors.startDate = 'Pick a start date.'
  if (!Number.isInteger(input.days) || input.days < 1 || input.days > api.MAX_PLAN_DAYS) {
    errors.days = `A plan has 1 to ${api.MAX_PLAN_DAYS} days.`
  }
  return Object.keys(errors).length > 0 ? errors : null
}

// kind = "recipe" (pick from the app) or "other" (a link or plain text).
function readEntryInput(form: FormData): api.PlanEntryInput {
  const text = (name: string) => String(form.get(name) ?? '').trim()
  const isRecipe = form.get('kind') === 'recipe'
  const slot: api.MealSlot = form.get('slot') === 'Lunch' ? 'Lunch' : 'Dinner'

  return {
    dayIndex: Number(form.get('dayIndex')),
    slot,
    recipeId: isRecipe ? Number(form.get('recipeId')) || null : null,
    title: isRecipe ? null : text('title') || null,
    url: isRecipe ? null : text('url') || null,
    portions: Number(form.get('portions')),
    ...readLeftovers(text('leftovers')),
  }
}

// The leftovers <select> sends "4:Lunch" (day index and meal), or "" for none.
function readLeftovers(value: string): Pick<api.PlanEntryInput, 'leftoversDayIndex' | 'leftoversSlot'> {
  const [day, slot] = value.split(':')
  if (day === '' || (slot !== 'Lunch' && slot !== 'Dinner')) return { leftoversDayIndex: null, leftoversSlot: null }
  return { leftoversDayIndex: Number(day), leftoversSlot: slot }
}

function checkEntryInput(input: api.PlanEntryInput, kind: FormDataEntryValue | null): PlanFormErrors | null {
  const errors: PlanFormErrors = {}
  if (kind === 'recipe' && input.recipeId === null) errors.recipeId = 'Pick a recipe.'
  if (kind !== 'recipe' && input.title === null) errors.title = "Type what you'll eat."
  if (!Number.isInteger(input.portions) || input.portions < 1 || input.portions > api.MAX_PORTIONS) {
    errors.portions = `Portions must be a whole number from 1 to ${api.MAX_PORTIONS}.`
  }
  return Object.keys(errors).length > 0 ? errors : null
}

// Runs an API call and turns a 400 (or 404/422) into form errors. Anything else goes to the error page.
async function call<T>(fn: () => Promise<T>): Promise<T | { ok: false; errors: PlanFormErrors }> {
  try {
    return await fn()
  } catch (error) {
    if (error instanceof api.ApiError && ([400, 404, 422].includes(error.status))) {
      return { ok: false, errors: toPlanFormErrors(error) }
    }
    throw error
  }
}

function toPlanFormErrors(error: api.ApiError): PlanFormErrors {
  if (error.status === 404) return { form: 'It was deleted in the meantime. Reload the page.' }

  const errors: PlanFormErrors = {}
  for (const [key, messages] of Object.entries(error.problem?.errors ?? {})) {
    const name = key.split(/[.[]/)[0]
    const field = name.charAt(0).toLowerCase() + name.slice(1)
    errors[field || 'form'] ??= messages.join(' ')
  }
  if (Object.keys(errors).length === 0) errors.form = error.problem?.title ?? 'Could not save.'
  return errors
}
