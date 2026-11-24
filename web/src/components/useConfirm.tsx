import { useCallback, useState } from 'react'
import ConfirmDialog, { type ConfirmOptions } from './ConfirmDialog.tsx'

type Request = ConfirmOptions & { resolve: (confirmed: boolean) => void }

/**
 * A styled replacement for window.confirm:
 *
 *   const [confirm, confirmDialog] = useConfirm()
 *   if (await confirm({ title: 'Remove meal?', confirmLabel: 'Remove' })) { ... }
 *   return <>{...}{confirmDialog}</>
 */
export function useConfirm() {
  const [request, setRequest] = useState<Request | null>(null)

  const confirm = useCallback(
    (options: ConfirmOptions) => new Promise<boolean>((resolve) => setRequest({ ...options, resolve })),
    [],
  )

  const dialog = request && (
    <ConfirmDialog
      {...request}
      onAnswer={(confirmed) => {
        request.resolve(confirmed)
        setRequest(null)
      }}
    />
  )

  return [confirm, dialog] as const
}
