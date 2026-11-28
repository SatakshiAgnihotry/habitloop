const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

export function parseDay(day: string | null | undefined): { y: number; m: number; d: number } | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(day ?? '');
  if (!match) return null;
  return { y: Number(match[1]), m: Number(match[2]), d: Number(match[3]) };
}

export function formatDay(day: string | null | undefined, withYear = false): string {
  const p = parseDay(day);
  if (!p) return day ?? '';
  const text = `${p.d} ${MONTHS[p.m - 1]}`;
  return withYear ? `${text} ${p.y}` : text;
}

export function formatDayRange(start: string, end: string): string {
  const s = parseDay(start);
  const e = parseDay(end);
  if (!s || !e) return `${start} – ${end}`;
  return s.y === e.y ? `${formatDay(start)} – ${formatDay(end, true)}` : `${formatDay(start, true)} – ${formatDay(end, true)}`;
}

export function todayIn(timeZone?: string, now: Date = new Date()): string {
  try {
    return new Intl.DateTimeFormat('en-CA', { timeZone, year: 'numeric', month: '2-digit', day: '2-digit' }).format(now);
  } catch {
    return new Intl.DateTimeFormat('en-CA', { year: 'numeric', month: '2-digit', day: '2-digit' }).format(now);
  }
}

export function formatDateTime(iso: string | null | undefined, timeZone?: string): string {
  if (!iso) return '';
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return iso;
  const options: Intl.DateTimeFormatOptions = { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' };
  try {
    return new Intl.DateTimeFormat('en-GB', { ...options, timeZone }).format(date);
  } catch {
    return new Intl.DateTimeFormat('en-GB', options).format(date);
  }
}

export type ChallengePhase = 'upcoming' | 'active' | 'ended';

export function challengePhase(startDate: string, endDate: string, today: string): ChallengePhase {
  if (today < startDate) return 'upcoming';
  if (today > endDate) return 'ended';
  return 'active';
}
