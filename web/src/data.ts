// Loaders (fetch data before a page renders) and actions (handle form posts).
// React Router calls these; components read the results with useLoaderData / useActionData.
import { data, redirect, type ActionFunctionArgs, type LoaderFunctionArgs } from 'react-router'
import * as api from './api.ts'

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

export async function newRecipeLoader({ request }: LoaderFunctionArgs) {
  return { tags: await api.listTags(request.signal) }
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

export async function deleteRecipeAction({ params }: ActionFunctionArgs) {
  await api.deleteRecipe(Number(params.id))
  return redirect('/')
}

export type FormField = 'title' | 'servings' | 'ingredients' | 'steps' | 'tags' | 'photo' | 'form'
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

  // Check everything first, so a bad photo doesn't leave a half-saved recipe.
  const errors: FormErrors = {}
  if (!input.title) errors.title = 'Give the recipe a title.'
  if (Number.isNaN(input.servings)) {
    errors.servings = `Servings must be a whole number from ${api.MIN_SERVINGS} to ${api.MAX_SERVINGS}.`
  }
  if (input.ingredients.length === 0) errors.ingredients = 'Add at least one ingredient.'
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

  try {
    if (photo) await api.uploadPhoto(recipe.id, photo)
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

  return redirect(`/recipes/${recipe.id}`)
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
  file: 'photo',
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
    return error.problem?.errors?.file?.join(' ') ?? error.message
  }
  return 'the server could not be reached.'
}
