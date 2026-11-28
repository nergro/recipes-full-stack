import { createBrowserRouter } from 'react-router'
import {
  editRecipeAction,
  editRecipeLoader,
  layoutLoader,
  loginAction,
  loginLoader,
  logoutAction,
  newRecipeAction,
  newRecipeLoader,
  notFoundLoader,
  recipeAction,
  recipeListLoader,
  recipeLoader,
} from './data.ts'
import {
  currentPlanLoader,
  newPlanAction,
  planAction,
  planIdeasLoader,
  planIngredientsLoader,
  planListLoader,
  planLoader,
} from './planData.ts'
import EditRecipe from './routes/EditRecipe.tsx'
import ErrorPage from './routes/ErrorPage.tsx'
import Layout from './routes/Layout.tsx'
import Loading from './routes/Loading.tsx'
import Login from './routes/Login.tsx'
import NewRecipe from './routes/NewRecipe.tsx'
import PlanDetail from './routes/PlanDetail.tsx'
import PlanIngredients from './routes/PlanIngredients.tsx'
import PlanList from './routes/PlanList.tsx'
import RecipeDetail from './routes/RecipeDetail.tsx'
import RecipeList from './routes/RecipeList.tsx'

export const router = createBrowserRouter([
  // Public: outside the layout, so its loader doesn't require a login.
  {
    path: '/login',
    loader: loginLoader,
    action: loginAction,
    Component: Login,
    ErrorBoundary: ErrorPage,
    HydrateFallback: Loading,
  },
  // Only an action: the header's "Log out" form posts here.
  { path: '/logout', action: logoutAction },
  {
    path: '/',
    loader: layoutLoader, // not logged in → redirect to /login
    Component: Layout,
    ErrorBoundary: ErrorPage,
    HydrateFallback: Loading, // shown while the first page's loader runs
    children: [
      {
        // Pages render inside the layout, so their errors keep the header visible.
        ErrorBoundary: ErrorPage,
        children: [
          { index: true, loader: recipeListLoader, Component: RecipeList },
          {
            path: 'recipes/new',
            loader: newRecipeLoader,
            action: newRecipeAction,
            Component: NewRecipe,
            // After a failed save, don't load (and import) the page again: the form keeps what was typed.
            shouldRevalidate: ({ formMethod, defaultShouldRevalidate }) =>
              formMethod?.toUpperCase() === 'POST' ? false : defaultShouldRevalidate,
          },
          { path: 'recipes/:id', loader: recipeLoader, action: recipeAction, Component: RecipeDetail },
          { path: 'recipes/:id/edit', loader: editRecipeLoader, action: editRecipeAction, Component: EditRecipe },
          { path: 'plan', loader: currentPlanLoader, Component: PlanDetail }, // this week's plan, at a link that stays the same
          { path: 'plans', loader: planListLoader, action: newPlanAction, Component: PlanList },
          { path: 'plans/:id', loader: planLoader, action: planAction, Component: PlanDetail },
          { path: 'plans/:id/ingredients', loader: planIngredientsLoader, Component: PlanIngredients },
          // Data only, for the plan page's ideas slider. Never reloaded by other actions on the page:
          // that would replace the ideas you're looking at with new random ones.
          { path: 'plans/:id/ideas', loader: planIdeasLoader, shouldRevalidate: () => false },
          { path: '*', loader: notFoundLoader },
        ],
      },
    ],
  },
])
