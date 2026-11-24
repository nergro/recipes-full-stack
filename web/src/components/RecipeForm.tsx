import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Form, Link, useActionData, useNavigation } from 'react-router'
import { MAX_SERVINGS, MIN_SERVINGS, type Recipe, type RecipeDraft, type TagCount } from '../api.ts'
import { parseTags, type FormActionData } from '../data.ts'
import PhotoField from './PhotoField.tsx'

// New recipes start at 4 servings: 2 people, 2 meals (dinner + leftovers), the usual batch.
const NEW_RECIPE_SERVINGS = 4

type Props = {
  recipe?: Recipe
  /** An imported recipe (new recipes only): fills the form, nothing is saved yet. */
  draft?: RecipeDraft | null
  allTags: TagCount[]
  cancelTo: string
  initialPhotoError?: string
  /** Sent along with the form, e.g. the plan and day a new recipe goes into. */
  hiddenFields?: Record<string, string>
}

// Used by both "New recipe" and "Edit recipe". Posts to the route's action (see data.ts).
export default function RecipeForm({ recipe, draft, allTags, cancelTo, initialPhotoError, hiddenFields }: Props) {
  const initial = recipe ?? draft ?? undefined
  const actionData = useActionData<FormActionData>()
  const errors = actionData?.errors ?? {}
  const navigation = useNavigation()
  const saving = navigation.state !== 'idle' && navigation.formData !== undefined
  const formRef = useRef<HTMLFormElement>(null)

  const [tags, setTags] = useState(recipe?.tags.join(', ') ?? '')
  const chosen = parseTags(tags).map((t) => t.toLowerCase())
  const suggestions = allTags.filter((t) => !chosen.includes(t.tag)).slice(0, 12)
  const siteSuggestions = (draft?.suggestedTags ?? []).filter((t) => !chosen.includes(t))

  function addTag(tag: string) {
    setTags((current) => [...parseTags(current), tag].join(', '))
  }

  // After a failed save, move focus to the first field with an error.
  useEffect(() => {
    if (actionData) formRef.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus()
  }, [actionData])

  return (
    <Form method="post" encType="multipart/form-data" className="recipe-form" ref={formRef}>
      {Object.entries(hiddenFields ?? {}).map(([name, value]) => (
        <input key={name} type="hidden" name={name} value={value} />
      ))}
      {errors.form && (
        <p className="form-error" role="alert">
          {errors.form}
        </p>
      )}

      <div className="title-row">
        <Field id="title" label="Title" error={errors.title}>
          <input
            id="title"
            name="title"
            defaultValue={initial?.title}
            required
            maxLength={200}
            autoFocus={!initial}
            aria-invalid={errors.title ? true : undefined}
            aria-describedby={errors.title ? 'title-error' : undefined}
          />
        </Field>

        <Field
          id="servings"
          label="Servings"
          hint={draft?.servings ? `The site says ${draft.servings}. Set how many portions it makes for you.` : 'Optional.'}
          error={errors.servings}
        >
          <input
            id="servings"
            name="servings"
            type="number"
            inputMode="numeric"
            min={MIN_SERVINGS}
            max={MAX_SERVINGS}
            step={1}
            defaultValue={recipe ? (recipe.servings ?? '') : (draft?.servings ?? NEW_RECIPE_SERVINGS)}
            placeholder={String(NEW_RECIPE_SERVINGS)}
            aria-invalid={errors.servings ? true : undefined}
            aria-describedby={errors.servings ? 'servings-hint servings-error' : 'servings-hint'}
          />
        </Field>
      </div>

      <div className="form-columns">
        <Field id="ingredients" label="Ingredients" hint="One per line. End a line with “:” to start a subsection, e.g. “For the sauce:”." error={errors.ingredients}>
          <textarea
            id="ingredients"
            name="ingredients"
            rows={9}
            defaultValue={initial?.ingredients.join('\n')}
            placeholder={'500 g beetroot\n1 l kefir\n2 cucumbers'}
            required
            aria-invalid={errors.ingredients ? true : undefined}
            aria-describedby={errors.ingredients ? 'ingredients-hint ingredients-error' : 'ingredients-hint'}
          />
        </Field>

        <Field id="steps" label="Steps" hint="One step per line, in order. Optional." error={errors.steps}>
          <textarea
            id="steps"
            name="steps"
            rows={9}
            defaultValue={initial?.steps.join('\n')}
            placeholder={'Boil the beetroot.\nGrate it and mix with kefir.'}
            aria-invalid={errors.steps ? true : undefined}
            aria-describedby={errors.steps ? 'steps-hint steps-error' : 'steps-hint'}
          />
        </Field>
      </div>

      <Field id="tags" label="Tags" hint="Separate with commas." error={errors.tags}>
        <input
          id="tags"
          name="tags"
          value={tags}
          onChange={(e) => setTags(e.currentTarget.value)}
          placeholder="soup, summer"
          autoComplete="off"
          aria-invalid={errors.tags ? true : undefined}
          aria-describedby={errors.tags ? 'tags-hint tags-error' : 'tags-hint'}
        />
        {siteSuggestions.length > 0 && (
          <div className="tag-suggestions">
            <span className="muted">From the site:</span>
            {siteSuggestions.map((t) => (
              <button key={t} type="button" className="chip" onClick={() => addTag(t)}>
                + {t}
              </button>
            ))}
          </div>
        )}
        {suggestions.length > 0 && (
          <div className="tag-suggestions">
            <span className="muted">Add:</span>
            {suggestions.map((t) => (
              <button key={t.tag} type="button" className="chip" onClick={() => addTag(t.tag)}>
                + {t.tag}
              </button>
            ))}
          </div>
        )}
      </Field>

      <Field id="sourceUrl" label="Source link" hint="Optional. Where the recipe comes from." error={errors.sourceUrl}>
        <input
          id="sourceUrl"
          name="sourceUrl"
          type="url"
          inputMode="url"
          maxLength={2000}
          defaultValue={recipe?.sourceUrl ?? draft?.sourceUrl ?? ''}
          placeholder="https://www.lamaistas.lt/receptas/…"
          aria-invalid={errors.sourceUrl ? true : undefined}
          aria-describedby={errors.sourceUrl ? 'sourceUrl-hint sourceUrl-error' : 'sourceUrl-hint'}
        />
      </Field>

      <PhotoField
        currentUrl={recipe?.photoUrl ?? null}
        importedUrl={draft?.imageUrl ?? null}
        error={actionData ? errors.photo : initialPhotoError}
      />

      <div className="form-actions">
        <button type="submit" className="button primary" disabled={saving}>
          {saving ? 'Saving…' : recipe ? 'Save changes' : 'Create recipe'}
        </button>
        <Link to={cancelTo} className="button ghost">
          Cancel
        </Link>
      </div>
    </Form>
  )
}

type FieldProps = { id: string; label: string; hint?: string; error?: string; children: ReactNode }

function Field({ id, label, hint, error, children }: FieldProps) {
  return (
    <div className={error ? 'field invalid' : 'field'}>
      <label htmlFor={id}>{label}</label>
      {children}
      {hint && (
        <p id={`${id}-hint`} className="hint">
          {hint}
        </p>
      )}
      {error && (
        <p id={`${id}-error`} className="field-error">
          {error}
        </p>
      )}
    </div>
  )
}
