// Typed client for the .NET API. Shapes match the C# records in api/Recipe.cs
// (System.Text.Json sends camelCase; DateTime becomes an ISO string).

export type RecipeSummary = {
  id: number
  title: string
  tags: string[]
  updatedAt: string
  photoUrl: string | null
  servings: number | null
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
}

export type TagCount = { tag: string; count: number }

export type RecipeInput = {
  title: string
  ingredients: string[]
  steps: string[]
  tags: string[]
  servings: number | null
}

// Same range as [Range(1, 100)] on RecipeInput.Servings.
export const MIN_SERVINGS = 1
export const MAX_SERVINGS = 100

// ASP.NET Core error body (ProblemDetails / ValidationProblemDetails).
export type ProblemDetails = {
  title?: string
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
