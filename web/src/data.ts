// Loaders (fetch data before a page renders) and actions (handle form posts).
// React Router calls these; components read the results with useLoaderData / useActionData.
import { data, redirect, type ActionFunctionArgs, type LoaderFunctionArgs } from 'react-router'
import * as api from './api.ts'
import { addDays } from './plan.ts'

// ---------- Auth ----------

// /login?redirectTo=/recipes/5, so after logging in you land where you were going.
export function loginPath(redirectTo: string) {
  return redirectTo === '/' ? '/login' : `/login?${new URLSearchParams({ redirectTo })}`
}

// Only follow local paths. "//evil.com" or "https://evil.com" would turn the login
// page into an open redirect that sends you to another site after logging in.
function safeRedirect(value: FormDataEntryValue | string | null) {
  return typeof value === 'string' && value.startsWith('/') && !value.startsWith('//') && !value.startsWith('/\\')
    ? value
    : '/'
}

// Runs for every page inside the layout. Not logged in → go to the login page.
// Its redirect wins over the page loaders' 401 errors, which run at the same time.
export async function layoutLoader({ request }: LoaderFunctionArgs) {
  const user = await api.getMe(request.signal)
  if (!user) {
    const url = new URL(request.url)
    throw redirect(loginPath(url.pathname + url.search))
  }
  return { user }
}

export async function loginLoader({ request }: LoaderFunctionArgs) {
  const redirectTo = safeRedirect(new URL(request.url).searchParams.get('redirectTo'))
  // Already logged in (e.g. opened /login from a bookmark): skip the form.
  if (await api.getMe(request.signal)) throw redirect(redirectTo)
  return { redirectTo }
}

export type LoginActionData = { error: string; username: string }

export async function loginAction({ request }: ActionFunctionArgs): Promise<LoginActionData | Response> {
  const form = await request.formData()
  const username = String(form.get('username') ?? '').trim()
  const password = String(form.get('password') ?? '')

  if (username === '' || password === '') {
    return { error: 'Enter your username and password.', username }
  }

  try {
    await api.login(username, password)
  } catch (error) {
    if (error instanceof api.ApiError && error.status === 401) {
      return { error: 'Wrong username or password.', username }
    }
    if (error instanceof api.ApiError && error.status === 429) {
      return { error: 'Too many attempts. Wait a minute, then try again.', username }
    }
    throw error
  }
  // The server set the cookie; every loader now runs again, logged in.
  return redirect(safeRedirect(form.get('redirectTo')))
}

export async function logoutAction() {
  await api.logout()
  return redirect('/login')
}

// ---------- Loaders ----------

export async function recipeListLoader({ request }: LoaderFunctionArgs) {
  const url = new URL(request.url)
  const q = url.searchParams.get('q')?.trim() ?? ''
  const tag = url.searchParams.get('tag')?.trim() ?? ''

  const [recipes, tags] = await Promise.all([
    api.listRecipes({ q, tag }, request.signal),
    api.listTags(request.signal),
  ])
  return { recipes, tags, q, tag }
}

export async function recipeLoader({ params, request }: LoaderFunctionArgs) {
  return { recipe: await loadRecipe(params.id, request.signal) }
}

// /recipes/new?url=… imports that page first and fills the form with what it found.
// &planId=5&day=2 (from a plan's ideas): once created, the recipe goes into that plan's dinner.
export async function newRecipeLoader({ request }: LoaderFunctionArgs) {
  const params = new URL(request.url).searchParams
  const url = params.get('url')?.trim() ?? ''
  const [tags, imported, placement] = await Promise.all([
    api.listTags(request.signal),
    url ? importDraft(url, request.signal) : null,
    loadPlacement(params, request.signal),
  ])
  return { tags, url, draft: imported?.draft ?? null, importError: imported?.error ?? null, placement }
}

export type Placement = { planId: number; dayIndex: number; date: string }

async function loadPlacement(params: URLSearchParams, signal: AbortSignal): Promise<Placement | null> {
  const planId = Number(params.get('planId'))
  const dayIndex = Number(params.get('day'))
  if (!Number.isInteger(planId) || planId <= 0 || !Number.isInteger(dayIndex) || dayIndex < 0) return null
  try {
    const plan = await api.getPlan(planId, signal)
    return dayIndex < plan.days ? { planId, dayIndex, date: addDays(plan.startDate, dayIndex) } : null
  } catch (error) {
    if (error instanceof api.ApiError && error.status === 404) return null // plan deleted: just a new recipe
    throw error
  }
}

async function importDraft(url: string, signal: AbortSignal): Promise<{ draft?: api.RecipeDraft; error?: string }> {
  try {
    return { draft: await api.importRecipe(url, signal) }
  } catch (error) {
    // 400 bad link, 422 no recipe data, 502 the site failed: all have a message for the user.
    if (error instanceof api.ApiError && [400, 422, 502].includes(error.status)) {
      const problem = error.problem
      return { error: problem?.errors?.Url?.join(' ') ?? problem?.detail ?? problem?.title ?? 'The import failed.' }
    }
    throw error
  }
}

export async function editRecipeLoader({ params, request }: LoaderFunctionArgs) {
  const [recipe, tags] = await Promise.all([
    loadRecipe(params.id, request.signal),
    api.listTags(request.signal),
  ])
  return { recipe, tags }
}

export function notFoundLoader(): never {
  throw data('Page not found', { status: 404 })
}

async function loadRecipe(idParam: string | undefined, signal: AbortSignal) {
  const id = Number(idParam)
  if (!Number.isInteger(id) || id <= 0) throw recipeNotFound()

  try {
    return await api.getRecipe(id, signal)
  } catch (error) {
    if (error instanceof api.ApiError && error.status === 404) throw recipeNotFound()
    throw error
  }
}

function recipeNotFound() {
  return data('Recipe not found', { status: 404 })
}

// ---------- Actions ----------

// The recipe page posts here: the star ("favourite") or Delete.
export async function recipeAction({ params, request }: ActionFunctionArgs) {
  const id = Number(params.id)
  const form = await request.formData()
  if (form.get('intent') === 'favourite') {
    await api.setFavourite(id, form.get('favourite') === 'true')
    return { ok: true }
  }
  await api.deleteRecipe(id)
  return redirect('/')
}

export type FormField = 'title' | 'servings' | 'ingredients' | 'steps' | 'tags' | 'sourceUrl' | 'photo' | 'form'
export type FormErrors = Partial<Record<FormField, string>>
export type FormActionData = { errors: FormErrors }

export function newRecipeAction({ request }: ActionFunctionArgs) {
  return saveRecipe(request)
}

export function editRecipeAction({ request, params }: ActionFunctionArgs) {
  return saveRecipe(request, Number(params.id))
}

// Create or update the recipe, then upload or remove the photo (a separate endpoint).
async function saveRecipe(request: Request, id?: number): Promise<FormActionData | Response> {
  const form = await request.formData()
  const input = readRecipeInput(form)
  const photoEntry = form.get('photo')
  const photo = photoEntry instanceof File && photoEntry.name !== '' ? photoEntry : null
  const removePhoto = form.get('removePhoto') === 'true'
  const importPhotoUrl = String(form.get('importPhotoUrl') ?? '') // the imported recipe's photo

  // Check everything first, so a bad photo doesn't leave a half-saved recipe.
  const errors: FormErrors = {}
  if (!input.title) errors.title = 'Give the recipe a title.'
  if (Number.isNaN(input.servings)) {
    errors.servings = `Servings must be a whole number from ${api.MIN_SERVINGS} to ${api.MAX_SERVINGS}.`
  }
  if (input.ingredients.length === 0) errors.ingredients = 'Add at least one ingredient.'
  if (input.sourceUrl !== null && !/^https?:\/\/\S+$/i.test(input.sourceUrl)) {
    errors.sourceUrl = 'Use a full web address starting with https://.'
  }
  const photoProblem = photo && api.checkPhoto(photo)
  if (photoProblem) errors.photo = photoProblem
  if (Object.keys(errors).length > 0) return { errors }

  let recipe: api.Recipe
  try {
    recipe = id === undefined ? await api.createRecipe(input) : await api.updateRecipe(id, input)
  } catch (error) {
    if (error instanceof api.ApiError && error.status === 400) return { errors: toFormErrors(error) }
    if (error instanceof api.ApiError && error.status === 404) throw recipeNotFound()
    throw error
  }

  // From a plan's ideas: put the new recipe into the chosen dinner, then go back to the plan.
  let backTo = `/recipes/${recipe.id}`
  const planId = Number(form.get('planId'))
  if (id === undefined && planId > 0) {
    try {
      await api.placeDinner(planId, { dayIndex: Number(form.get('dayIndex')), recipeId: recipe.id })
      backTo = `/plans/${planId}`
    } catch (error) {
      // The dinner got taken (or the plan deleted) meanwhile. The recipe is saved: show it instead.
      if (!(error instanceof api.ApiError && (error.status === 400 || error.status === 404))) throw error
    }
  }

  try {
    if (photo) await api.uploadPhoto(recipe.id, photo)
    else if (importPhotoUrl) await api.photoFromUrl(recipe.id, importPhotoUrl)
    else if (removePhoto && recipe.photoUrl) await api.deletePhoto(recipe.id)
  } catch (error) {
    // The recipe itself is saved. A new recipe now exists, so continue on its edit page
    // (submitting the "new" form again would create a duplicate).
    const message = `The recipe was saved, but the photo failed: ${photoErrorMessage(error)}`
    if (id === undefined) {
      return redirect(`/recipes/${recipe.id}/edit?photoError=${encodeURIComponent(message)}`)
    }
    return { errors: { photo: message } }
  }

  return redirect(backTo)
}

function readRecipeInput(form: FormData): api.RecipeInput {
  const text = (name: string) => String(form.get(name) ?? '')
  const lines = (name: string) => text(name).split('\n').map((s) => s.trim()).filter(Boolean)

  return {
    title: text('title').trim(),
    ingredients: lines('ingredients'),
    steps: lines('steps'),
    tags: parseTags(text('tags')),
    servings: parseServings(text('servings')),
    sourceUrl: text('sourceUrl').trim() || null,
  }
}

// Empty = not specified (null). Anything that isn't a whole number in range becomes NaN,
// which saveRecipe reports as a field error before calling the API.
function parseServings(value: string): number | null {
  const trimmed = value.trim()
  if (trimmed === '') return null
  const n = Number(trimmed)
  return Number.isInteger(n) && n >= api.MIN_SERVINGS && n <= api.MAX_SERVINGS ? n : NaN
}

export function parseTags(value: string): string[] {
  return value.split(',').map((s) => s.trim()).filter(Boolean)
}

// Server keys are C# property names ("Title", "Ingredients") or "file" for photos.
const serverFieldToFormField: Record<string, FormField> = {
  title: 'title',
  servings: 'servings',
  ingredients: 'ingredients',
  steps: 'steps',
  tags: 'tags',
  sourceurl: 'sourceUrl',
  file: 'photo',
  url: 'photo', // photo-from-url
}

function toFormErrors(error: api.ApiError): FormErrors {
  const errors: FormErrors = {}
  for (const [key, messages] of Object.entries(error.problem?.errors ?? {})) {
    const field = serverFieldToFormField[key.toLowerCase().split(/[.[]/)[0]] ?? 'form'
    errors[field] ??= messages.join(' ')
  }
  if (Object.keys(errors).length === 0) {
    errors.form = error.problem?.title ?? 'The recipe could not be saved.'
  }
  return errors
}

function photoErrorMessage(error: unknown): string {
  if (error instanceof api.ApiError) {
    const problem = error.problem
    return problem?.errors?.file?.join(' ') ?? problem?.errors?.Url?.join(' ') ?? problem?.detail ?? error.message
  }
  return 'the server could not be reached.'
}
