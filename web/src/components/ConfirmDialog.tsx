import { useEffect, useRef, type ReactNode } from 'react'

export type ConfirmOptions = {
  title: string
  message?: ReactNode
  confirmLabel: string
}

/** A styled replacement for window.confirm. Use it through useConfirm (useConfirm.tsx). */
export default function ConfirmDialog({
  title,
  message,
  confirmLabel,
  onAnswer,
}: ConfirmOptions & { onAnswer: (confirmed: boolean) => void }) {
  const ref = useRef<HTMLDialogElement>(null)

  useEffect(() => {
    const dialog = ref.current
    if (dialog && !dialog.open) dialog.showModal()
  }, [])

  return (
    <dialog
      ref={ref}
      className="confirm-dialog"
      aria-labelledby="confirm-title"
      aria-describedby={message ? 'confirm-message' : undefined}
      onCancel={(e) => {
        // Escape key: answer "no" ourselves instead of letting the browser close it.
        e.preventDefault()
        onAnswer(false)
      }}
      onClick={(e) => {
        // A click on the backdrop lands on the <dialog> itself, outside its content box.
        if (e.target === e.currentTarget) onAnswer(false)
      }}
    >
      <div className="confirm-body">
        <span className="confirm-icon" aria-hidden="true">
          ✕
        </span>
        <div>
          <h2 id="confirm-title">{title}</h2>
          {message && (
            <div id="confirm-message" className="confirm-message">
              {message}
            </div>
          )}
        </div>
      </div>
      <div className="confirm-actions">
        {/* Cancel has focus, so a stray Enter doesn't delete anything. */}
        <button type="button" className="button ghost" onClick={() => onAnswer(false)} autoFocus>
          Cancel
        </button>
        <button type="button" className="button danger-solid" onClick={() => onAnswer(true)}>
          {confirmLabel}
        </button>
      </div>
    </dialog>
  )
}
