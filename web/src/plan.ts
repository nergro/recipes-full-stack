// Pure helpers for meal plans: dates, which plan is "current", and laying entries out by day.
// Dates are "YYYY-MM-DD" strings in local time (C# DateOnly), so they compare correctly as text.
import type { MealSlot, Plan, PlanEntry, PlanSummary } from './api.ts'

/** How many people eat each meal. One portion = one person, one meal. */
export const PEOPLE = 2
export const DEFAULT_PLAN_DAYS = 5

/** Cooked for this meal and one more (leftovers) = 4 portions; one meal = 2. */
export function defaultPortions(hasLeftovers: boolean) {
  return hasLeftovers ? PEOPLE * 2 : PEOPLE
}

// ---------- Meals in time order ----------

/** A meal in the plan: day 0 lunch, day 0 dinner, day 1 lunch, ... */
export type Meal = { dayIndex: number; slot: MealSlot }

/** Position in time: day 0 lunch = 0, day 0 dinner = 1, day 1 lunch = 2, ... (same as MealOrder in C#) */
export function mealOrder(meal: Meal): number {
  return meal.dayIndex * 2 + (meal.slot === 'Dinner' ? 1 : 0)
}

export function mealAt(order: number): Meal {
  return { dayIndex: Math.floor(order / 2), slot: order % 2 === 0 ? 'Lunch' : 'Dinner' }
}

export function leftoversOf(entry: PlanEntry): Meal | null {
  return entry.leftoversDayIndex !== null && entry.leftoversSlot !== null
    ? { dayIndex: entry.leftoversDayIndex, slot: entry.leftoversSlot }
    : null
}

/** New dinners: leftovers for lunch the next day (if the plan has one). New lunches: none. */
export function defaultLeftovers(meal: Meal, planDays: number): Meal | null {
  return meal.slot === 'Dinner' && meal.dayIndex + 1 < planDays ? { dayIndex: meal.dayIndex + 1, slot: 'Lunch' } : null
}

/**
 * A meal named relative to another one (not to today's date): "dinner the same day",
 * "lunch the next day", "dinner the day before", or with the date when it's further away.
 */
export function describeMeal(meal: Meal, from: Meal, startDate: string): string {
  const slot = meal.slot.toLowerCase()
  const diff = meal.dayIndex - from.dayIndex
  if (diff === 0) return `${slot} the same day`
  if (diff === 1) return `${slot} the next day`
  if (diff === -1) return `${slot} the day before`
  return `${slot} on ${formatDay(addDays(startDate, meal.dayIndex))}`
}

// ---------- Dates ----------

function parseDate(iso: string): Date {
  const [year, month, day] = iso.split('-').map(Number)
  return new Date(year, month - 1, day)
}

function toIsoDate(date: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`
}

export function addDays(iso: string, days: number): string {
  const date = parseDate(iso)
  date.setDate(date.getDate() + days) // handles month ends and daylight saving
  return toIsoDate(date)
}

export function todayIso(): string {
  return toIsoDate(new Date())
}

/** The day after the plan's last day. */
export function planEnd(plan: { startDate: string; days: number }): string {
  return addDays(plan.startDate, plan.days)
}

const dayFormat = new Intl.DateTimeFormat('en-GB', { weekday: 'short', day: 'numeric', month: 'short' })
const rangeFormat = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric' })

/** "Wed 25 Nov" */
export function formatDay(iso: string): string {
  return dayFormat.format(parseDate(iso))
}

/** "25 Nov – 1 Dec 2026" */
export function formatPlanRange(plan: { startDate: string; days: number }): string {
  return rangeFormat.formatRange(parseDate(plan.startDate), parseDate(addDays(plan.startDate, plan.days - 1)))
}

// ---------- Which plan ----------

export type PlanStatus = 'current' | 'upcoming' | 'past'

export function planStatus(plan: PlanSummary, today = todayIso()): PlanStatus {
  if (plan.startDate > today) return 'upcoming'
  return planEnd(plan) > today ? 'current' : 'past'
}

/** The plan that covers today, else the next upcoming one, else null. */
export function pickCurrentPlan(plans: PlanSummary[], today = todayIso()): PlanSummary | null {
  // plans arrive newest start first, so find() picks the latest-starting match
  const current = plans.find((p) => planStatus(p, today) === 'current')
  if (current) return current
  const upcoming = plans.filter((p) => planStatus(p, today) === 'upcoming')
  return upcoming.at(-1) ?? null
}

/** A new plan starts where the latest one ends, or today if that's already over. */
export function suggestedStartDate(plans: PlanSummary[], today = todayIso()): string {
  const latestEnd = plans.map(planEnd).sort().at(-1)
  return latestEnd && latestEnd > today ? latestEnd : today
}

// ---------- Days ----------

export type PlanDay = {
  index: number
  date: string
  lunch: PlanEntry[]
  dinner: PlanEntry[]
  /** Earlier meals whose leftovers are eaten here. */
  leftovers: Record<MealSlot, PlanEntry[]>
  notes: Record<MealSlot, string | null>
}

export function planDays(plan: Plan): PlanDay[] {
  const days: PlanDay[] = Array.from({ length: plan.days }, (_, index) => ({
    index,
    date: addDays(plan.startDate, index),
    lunch: [],
    dinner: [],
    leftovers: { Lunch: [], Dinner: [] },
    notes: { Lunch: null, Dinner: null },
  }))

  for (const note of plan.notes) {
    const day = days[note.dayIndex]
    if (day) day.notes[note.slot] = note.text
  }

  for (const entry of plan.entries) {
    const day = days[entry.dayIndex]
    if (!day) continue
    if (entry.slot === 'Lunch') day.lunch.push(entry)
    else day.dinner.push(entry)

    const target = leftoversOf(entry)
    if (target) days[target.dayIndex]?.leftovers[target.slot].push(entry)
  }
  return days
}

// ---------- Search ----------

/** Lowercase without accents, so "silke" finds "Šilkė" (same idea as TextNormalizer.cs). */
export function normalize(text: string): string {
  return text.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase()
}
