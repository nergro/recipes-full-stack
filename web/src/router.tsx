import { createBrowserRouter } from 'react-router'
import {
  deleteRecipeAction,
  editRecipeAction,
  editRecipeLoader,
  layoutLoader,
  loginAction,
  loginLoader,
  logoutAction,
  newRecipeAction,
  newRecipeLoader,
  notFoundLoader,
  recipeListLoader,
  recipeLoader,
} from './data.ts'
import EditRecipe from './routes/EditRecipe.tsx'
import ErrorPage from './routes/ErrorPage.tsx'
import Layout from './routes/Layout.tsx'
import Loading from './routes/Loading.tsx'
import Login from './routes/Login.tsx'
import NewRecipe from './routes/NewRecipe.tsx'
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
          { path: 'recipes/new', loader: newRecipeLoader, action: newRecipeAction, Component: NewRecipe },
          { path: 'recipes/:id', loader: recipeLoader, action: deleteRecipeAction, Component: RecipeDetail },
          { path: 'recipes/:id/edit', loader: editRecipeLoader, action: editRecipeAction, Component: EditRecipe },
          { path: '*', loader: notFoundLoader },
        ],
      },
    ],
  },
])
