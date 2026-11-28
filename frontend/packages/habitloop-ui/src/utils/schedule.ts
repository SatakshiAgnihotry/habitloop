import type { HabitSchedule, Weekday } from '../types';

export const WEEKDAYS: readonly Weekday[] = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];

export function shortDay(day: Weekday | string): string {
  return day.slice(0, 3);
}

export function sortDays(days: readonly (Weekday | string)[]): Weekday[] {
  return WEEKDAYS.filter(d => days.includes(d));
}

function timesPerWeekText(n: number): string {
  if (n === 1) return 'Once a week';
  if (n === 2) return 'Twice a week';
  if (n >= 7) return 'Every day';
  return `${n} times a week`;
}

function daysText(days: readonly (Weekday | string)[]): string {
  const sorted = sortDays(days);
  if (sorted.length === 7) return 'Every day';
  if (sorted.length === 5 && sorted.every(d => d !== 'Saturday' && d !== 'Sunday')) return 'Weekdays';
  if (sorted.length === 2 && sorted[0] === 'Saturday' && sorted[1] === 'Sunday') return 'Weekends';
  if (sorted.length === 0) return 'No days picked';
  return sorted.map(shortDay).join(', ');
}

export function describeSchedule(schedule: HabitSchedule | null | undefined): string {
  if (!schedule) return '';
  let text: string;
  switch (schedule.frequencyType) {
    case 'Daily':
      text = 'Every day';
      break;
    case 'SpecificDays':
      text = daysText(schedule.daysOfWeek ?? []);
      break;
    case 'TimesPerWeek':
      text = timesPerWeekText(schedule.timesPerWeek ?? 1);
      break;
    default:
      text = String(schedule.frequencyType);
  }
  return schedule.preferredTime ? `${text} at ${schedule.preferredTime}` : text;
}
