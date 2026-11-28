export { formatDateTime, formatDay, formatDayRange, todayIn } from '@habitloop/ui';

function toUtc(day: string): Date | null {
	const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(day);
	if (!match) return null;
	const date = new Date(Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3])));
	return date.getUTCDate() === Number(match[3]) ? date : null;
}

function toDay(date: Date): string {
	return date.toISOString().slice(0, 10);
}

export function isDay(day: string | null | undefined): day is string {
	return !!day && toUtc(day) !== null;
}

export function addDays(day: string, days: number): string {
	const date = toUtc(day);
	if (!date) return day;
	date.setUTCDate(date.getUTCDate() + days);
	return toDay(date);
}

export function daysInclusive(start: string, end: string): number {
	const s = toUtc(start);
	const e = toUtc(end);
	if (!s || !e) return 0;
	return Math.max(0, Math.round((e.getTime() - s.getTime()) / 86_400_000) + 1);
}

const WEEKDAY_NAMES = [
	'Sunday',
	'Monday',
	'Tuesday',
	'Wednesday',
	'Thursday',
	'Friday',
	'Saturday'
] as const;

export function weekdayOf(day: string): string {
	const date = toUtc(day);
	return date ? WEEKDAY_NAMES[date.getUTCDay()] : '';
}

export function browserTimezone(): string {
	try {
		return Intl.DateTimeFormat().resolvedOptions().timeZone || 'Asia/Kolkata';
	} catch {
		return 'Asia/Kolkata';
	}
}

export function timezoneOptions(current: string): string[] {
	let zones: string[];
	try {
		zones = (Intl as unknown as { supportedValuesOf(key: string): string[] }).supportedValuesOf(
			'timeZone'
		);
	} catch {
		zones = [];
	}
	const all = new Set(['UTC', 'Asia/Kolkata', ...zones, current].filter(Boolean));
	return [...all].sort((a, b) => (a === 'UTC' ? -1 : b === 'UTC' ? 1 : a.localeCompare(b)));
}

export function hourLabel(hour: number): string {
	return `${String(hour).padStart(2, '0')}:00`;
}
