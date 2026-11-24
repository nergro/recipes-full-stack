// Typed client for the .NET API. Shapes match the C# records in api/Recipe.cs
// (System.Text.Json sends camelCase; DateTime becomes an ISO string).

export type RecipeSummary = {
  id: number
  title: string
  tags: string[]
  updatedAt: string
  photoUrl: string | null
  servings: number | null
  favourite: boolean
}

export type Recipe = {
  id: number
  title: string
  ingredients: string[]
  steps: string[]
  tags: string[]
  createdAt: string
  updatedAt: string
  photoUrl: string | null
  servings: number | null
  sourceUrl: string | null // the page it was imported from
  favourite: boolean // suggested more often in meal plans
}

export type TagCount = { tag: string; count: number }

export type RecipeInput = {
  title: string
  ingredients: string[]
  steps: string[]
  tags: string[]
  servings: number | null
  sourceUrl: string | null
}

/** A recipe read from another website, not saved yet (C# RecipeDraft). */
export type RecipeDraft = {
  title: string
  ingredients: string[]
  steps: string[]
  servings: number | null
  suggestedTags: string[] // the site's categories, offered as tags
  imageUrl: string | null
  sourceUrl: string
}

// Same range as [Range(1, 100)] on RecipeInput.Servings.
export const MIN_SERVINGS = 1
export const MAX_SERVINGS = 100

// ASP.NET Core error body (ProblemDetails / ValidationProblemDetails).
export type ProblemDetails = {
  title?: string
  detail?: string
  status?: number
  errors?: Record<string, string[]>
}

export class ApiError extends Error {
  readonly status: number
  readonly problem: ProblemDetails | null

  constructor(status: number, problem: ProblemDetails | null) {
    super(problem?.title ?? `Request failed with status ${status}`)
    this.name = 'ApiError'
    this.status = status
    this.problem = problem
  }
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(`/api${path}`, init)

  if (!response.ok) {
    const problem = await response.json().catch(() => null)
    throw new ApiError(response.status, problem)
  }

  if (response.status === 204) {
    return undefined as T
  }
  return response.json()
}

function sendJson(method: 'POST' | 'PUT', body: unknown): RequestInit {
  return {
    method,
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  }
}

// ---------- Auth (cookie based: the browser stores and sends the cookie, JS never sees it) ----------

export type User = { username: string }

// The logged-in user, or null when there's no valid cookie (401).
export async function getMe(signal?: AbortSignal): Promise<User | null> {
  try {
    return await request<User>('/auth/me', { signal })
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) return null
    throw error
  }
}

export function login(username: string, password: string) {
  return request<User>('/auth/login', sendJson('POST', { username, password }))
}

export function logout() {
  return request<void>('/auth/logout', { method: 'POST' })
}

// ---------- Recipes ----------

export function listRecipes(filter: { q?: string; tag?: string }, signal?: AbortSignal) {
  const params = new URLSearchParams()
  if (filter.q) params.set('q', filter.q)
  if (filter.tag) params.set('tag', filter.tag)
  const query = params.size > 0 ? `?${params}` : ''
  return request<RecipeSummary[]>(`/recipes${query}`, { signal })
}

export function listTags(signal?: AbortSignal) {
  return request<TagCount[]>('/recipes/tags', { signal })
}

export function getRecipe(id: number, signal?: AbortSignal) {
  return request<Recipe>(`/recipes/${id}`, { signal })
}

export function createRecipe(input: RecipeInput) {
  return request<Recipe>('/recipes', sendJson('POST', input))
}

export function updateRecipe(id: number, input: RecipeInput) {
  return request<Recipe>(`/recipes/${id}`, sendJson('PUT', input))
}

export function deleteRecipe(id: number) {
  return request<void>(`/recipes/${id}`, { method: 'DELETE' })
}

export function uploadPhoto(id: number, file: File) {
  const body = new FormData()
  body.append('file', file) // must match the IFormFile parameter name
  // No Content-Type header: the browser sets multipart/form-data with the boundary.
  return request<Recipe>(`/recipes/${id}/photo`, { method: 'POST', body })
}

// Reads the recipe data on another site's page. Nothing is saved.
export function importRecipe(url: string, signal?: AbortSignal) {
  return request<RecipeDraft>('/recipes/import', { ...sendJson('POST', { url }), signal })
}

// The server downloads the image (the browser can't, other sites don't allow it).
export function photoFromUrl(id: number, url: string) {
  return request<Recipe>(`/recipes/${id}/photo-from-url`, sendJson('POST', { url }))
}

// The star. Doesn't change updatedAt, so the recipe keeps its place in the list.
export function setFavourite(id: number, favourite: boolean) {
  return request<Recipe>(`/recipes/${id}/favourite`, sendJson('PUT', { favourite }))
}

export function deletePhoto(id: number) {
  return request<Recipe>(`/recipes/${id}/photo`, { method: 'DELETE' })
}

// Same rules as PhotoStorage on the server, checked before uploading.
export const PHOTO_TYPES = ['image/jpeg', 'image/png', 'image/webp']
export const MAX_PHOTO_BYTES = 20 * 1024 * 1024

export function checkPhoto(file: File): string | null {
  if (!PHOTO_TYPES.includes(file.type)) return 'Only JPEG, PNG or WebP images are allowed.'
  if (file.size === 0 || file.size > MAX_PHOTO_BYTES) return 'Photo must be 20 MB or smaller.'
  return null
}

// ---------- Meal plans (shapes match api/MealPlan.cs) ----------

export type MealSlot = 'Lunch' | 'Dinner'

export type PlanSummary = {
  id: number
  startDate: string // "2026-11-25" (a date without time, C# DateOnly)
  days: number
  entryCount: number
  meals: string[] // dish titles in plan order, each once
}

export type PlanEntry = {
  id: number
  dayIndex: number // 0 = startDate
  slot: MealSlot
  recipeId: number | null
  title: string
  url: string | null
  portions: number
  // The later meal where the leftovers get eaten; both null = no leftovers.
  leftoversDayIndex: number | null
  leftoversSlot: MealSlot | null
  photoUrl: string | null
  recipeServings: number | null
  // Picked by Suggest and not kept yet: Suggest again (or swapping it) may replace it.
  suggested: boolean
}

/** What Suggest did: dinners it filled, and empty dinners it found no recipe for. */
export type SuggestResult = { added: number; unfilled: number }

/** A note on one meal slot ("eating alone"). At most one per slot. */
export type PlanNote = {
  dayIndex: number
  slot: MealSlot
  text: string
}

export type Plan = {
  id: number
  startDate: string
  days: number
  createdAt: string
  updatedAt: string
  entries: PlanEntry[]
  notes: PlanNote[]
}

export type PlanInput = { startDate: string; days: number }

/** Creating a plan can start from a copy of another plan's meals and notes. */
export type NewPlanInput = PlanInput & { copyFromPlanId: number | null }

export type PlanEntryInput = {
  dayIndex: number
  slot: MealSlot
  recipeId: number | null
  title: string | null
  url: string | null
  portions: number
  leftoversDayIndex: number | null
  leftoversSlot: MealSlot | null
}

// Same limits as MealPlan.MaxDays and [Range(1, 100)] on PlanEntryInput.Portions.
export const MAX_PLAN_DAYS = 14
export const MAX_PORTIONS = 100
export const MAX_NOTE_LENGTH = 500 // PlanNote.MaxLength

export function listPlans(signal?: AbortSignal) {
  return request<PlanSummary[]>('/plans', { signal })
}

export function getPlan(id: number, signal?: AbortSignal) {
  return request<Plan>(`/plans/${id}`, { signal })
}

export function createPlan(input: NewPlanInput) {
  return request<Plan>('/plans', sendJson('POST', input))
}

export function updatePlan(id: number, input: PlanInput) {
  return request<Plan>(`/plans/${id}`, sendJson('PUT', input))
}

export function deletePlan(id: number) {
  return request<void>(`/plans/${id}`, { method: 'DELETE' })
}

export function addPlanEntry(planId: number, input: PlanEntryInput) {
  return request<PlanEntry>(`/plans/${planId}/entries`, sendJson('POST', input))
}

export function updatePlanEntry(planId: number, entryId: number, input: PlanEntryInput) {
  return request<PlanEntry>(`/plans/${planId}/entries/${entryId}`, sendJson('PUT', input))
}

export function deletePlanEntry(planId: number, entryId: number) {
  return request<void>(`/plans/${planId}/entries/${entryId}`, { method: 'DELETE' })
}

// Creates or replaces the slot's note; empty text removes it (the server answers 204).
export function savePlanNote(planId: number, note: PlanNote) {
  return request<PlanNote | undefined>(`/plans/${planId}/notes`, sendJson('PUT', note))
}

// ---------- Suggest ----------

/** Fills the plan's empty dinners; replaces earlier suggestions that weren't kept. */
export function suggestMeals(planId: number) {
  return request<SuggestResult>(`/plans/${planId}/suggest`, { method: 'POST' })
}

/** Swaps one meal for another suggested recipe. 422 when there's nothing else to pick. */
export function rerollEntry(planId: number, entryId: number) {
  return request<PlanEntry>(`/plans/${planId}/entries/${entryId}/reroll`, { method: 'POST' })
}

export function keepEntry(planId: number, entryId: number) {
  return request<void>(`/plans/${planId}/entries/${entryId}/keep`, { method: 'POST' })
}

export function keepAllEntries(planId: number) {
  return request<void>(`/plans/${planId}/keep`, { method: 'POST' })
}

// ---------- Recipe ideas from lamaistas.lt ----------

/** A recipe on another site; nothing is saved until it's imported. */
export type RecipeIdea = { title: string; url: string; imageUrl: string | null; protein: string | null }

/** A fresh handful each call. 502 when the site can't be read. */
export function getPlanIdeas(planId: number, signal?: AbortSignal) {
  return request<RecipeIdea[]>(`/plans/${planId}/ideas`, { signal })
}

/** Puts a recipe into a dinner (replacing a suggestion that wasn't kept), with leftovers for the next lunch. */
export function placeDinner(planId: number, input: { dayIndex: number; recipeId: number }) {
  return request<PlanEntry>(`/plans/${planId}/dinners`, sendJson('POST', input))
}
