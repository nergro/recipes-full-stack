// Shown instead of a photo: the recipe's first letter on a warm tone picked from its title.
const tones = ['tone-1', 'tone-2', 'tone-3', 'tone-4', 'tone-5']

export default function PhotoPlaceholder({ title }: { title: string }) {
  let hash = 0
  for (const char of title) hash = (hash * 31 + char.charCodeAt(0)) >>> 0

  return (
    <span className={`photo-placeholder ${tones[hash % tones.length]}`} aria-hidden="true">
      {title.trim().charAt(0).toUpperCase() || '?'}
    </span>
  )
}
