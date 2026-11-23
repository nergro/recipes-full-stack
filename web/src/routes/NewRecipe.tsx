import { Link, useLoaderData } from 'react-router'
import RecipeForm from '../components/RecipeForm.tsx'
import type { newRecipeLoader } from '../data.ts'

export default function NewRecipe() {
  const { tags } = useLoaderData<typeof newRecipeLoader>()

  return (
    <div className="form-page">
      <title>New recipe · Recipes</title>
      <Link to="/" className="back-link">
        ← All recipes
      </Link>
      <h1>New recipe</h1>
      <RecipeForm allTags={tags} cancelTo="/" />
    </div>
  )
}
