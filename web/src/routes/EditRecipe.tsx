import { Link, useLoaderData, useSearchParams } from 'react-router'
import RecipeForm from '../components/RecipeForm.tsx'
import type { editRecipeLoader } from '../data.ts'

export default function EditRecipe() {
  const { recipe, tags } = useLoaderData<typeof editRecipeLoader>()
  const [searchParams] = useSearchParams()
  const backTo = `/recipes/${recipe.id}`

  return (
    <div className="form-page">
      <title>{`Edit ${recipe.title} · Recipes`}</title>
      <Link to={backTo} className="back-link">
        ← {recipe.title}
      </Link>
      <h1>Edit recipe</h1>
      <RecipeForm
        key={recipe.id}
        recipe={recipe}
        allTags={tags}
        cancelTo={backTo}
        initialPhotoError={searchParams.get('photoError') ?? undefined}
      />
    </div>
  )
}
