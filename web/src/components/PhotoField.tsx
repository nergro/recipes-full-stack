import { useEffect, useRef, useState, type ChangeEvent } from 'react'
import { checkPhoto, PHOTO_TYPES } from '../api.ts'

type Props = {
  currentUrl: string | null
  /** An imported recipe's photo on its own site; downloaded on save unless the user drops it. */
  importedUrl?: string | null
  error?: string
}

// File picker with a preview. The chosen file is sent with the form as "photo";
// the hidden "removePhoto" field asks the action to delete the current photo, and
// "importPhotoUrl" asks it to download the imported recipe's photo.
export default function PhotoField({ currentUrl, importedUrl = null, error }: Props) {
  const inputRef = useRef<HTMLInputElement>(null)
  const [preview, setPreview] = useState<string | null>(null) // object URL of the chosen file
  const [removed, setRemoved] = useState(false)
  const [localError, setLocalError] = useState<string | null>(null)

  // Free the object URL when it's replaced or the form goes away.
  useEffect(() => {
    return () => {
      if (preview) URL.revokeObjectURL(preview)
    }
  }, [preview])

  function onChange(e: ChangeEvent<HTMLInputElement>) {
    const file = e.currentTarget.files?.[0]
    if (!file) {
      setPreview(null)
      return
    }

    const problem = checkPhoto(file)
    if (problem) {
      e.currentTarget.value = ''
      setPreview(null)
      setLocalError(problem)
      return
    }

    setLocalError(null)
    setRemoved(false)
    setPreview(URL.createObjectURL(file))
  }

  function clearChoice() {
    if (inputRef.current) inputRef.current.value = ''
    setPreview(null)
    setLocalError(null)
  }

  // An imported photo stands in for "current" until a file is chosen or it's dropped.
  const existing = currentUrl ?? importedUrl
  const shown = preview ?? (removed ? null : existing)
  const usingImported = importedUrl !== null && currentUrl === null && !preview && !removed
  const message = localError ?? error

  return (
    <fieldset className={message ? 'field photo-field invalid' : 'field photo-field'}>
      <legend>Photo</legend>
      <div className="photo-field-body">
        <div className="photo-preview">
          {shown ? <img src={shown} alt="Recipe photo preview" /> : <span className="muted">No photo</span>}
        </div>

        <div className="photo-controls">
          <div className="row">
            <label className="button">
              {shown ? 'Replace photo' : 'Choose photo'}
              <input
                ref={inputRef}
                type="file"
                name="photo"
                accept={PHOTO_TYPES.join(',')}
                onChange={onChange}
                className="visually-hidden"
                aria-describedby="photo-hint"
              />
            </label>

            {preview && (
              <button type="button" className="button ghost" onClick={clearChoice}>
                {existing && !removed ? (currentUrl ? 'Keep current photo' : 'Use the site’s photo') : 'Clear'}
              </button>
            )}
            {!preview && existing && !removed && (
              <button type="button" className="button ghost danger-text" onClick={() => setRemoved(true)}>
                {usingImported ? 'Don’t use this photo' : 'Remove photo'}
              </button>
            )}
            {!preview && removed && (
              <button type="button" className="button ghost" onClick={() => setRemoved(false)}>
                Undo remove
              </button>
            )}
          </div>

          <p id="photo-hint" className="hint">
            {usingImported
              ? `The photo from ${hostname(importedUrl ?? '')}. It’s downloaded when you save.`
              : removed && !preview
                ? currentUrl
                  ? 'The photo will be removed when you save.'
                  : 'No photo will be saved.'
                : 'JPEG, PNG or WebP, up to 20 MB.'}
          </p>
          {message && (
            <p className="field-error" role="alert">
              {message}
            </p>
          )}
        </div>
      </div>
      <input type="hidden" name="removePhoto" value={removed ? 'true' : ''} />
      <input type="hidden" name="importPhotoUrl" value={usingImported ? (importedUrl ?? '') : ''} />
    </fieldset>
  )
}

function hostname(url: string) {
  try {
    return new URL(url).hostname.replace(/^www\./, '')
  } catch {
    return 'the site'
  }
}
