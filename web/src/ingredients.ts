// Helpers for free-text ingredient lines (shared by the recipe page and the plan's ingredients page).

/**
 * A line ending with ":" ("For the sauce:") starts a subsection, not an ingredient.
 * Only a colon at the end counts, so "Flour: 200 g" stays a normal ingredient.
 */
export function groupHeading(line: string): string | null {
  const text = line.trim()
  return text.length > 1 && text.endsWith(':') ? text.slice(0, -1).trim() : null
}
