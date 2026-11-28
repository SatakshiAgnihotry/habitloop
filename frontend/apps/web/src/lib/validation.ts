import { addDays, daysInclusive, isDay } from './dates';
import { TARGET_UNITS } from './types';
import type { HabitSchedule } from './types';

export type Errors = Record<string, string>;

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const TIME = /^([01]\d|2[0-3]):[0-5]\d$/;

function length(
	errors: Errors,
	field: string,
	value: string,
	min: number,
	max: number,
	label: string
) {
	const text = value.trim();
	if (min > 0 && !text) errors[field] = `${label} is required.`;
	else if (text.length < min || text.length > max)
		errors[field] =
			min > 0
				? `${label} must be ${min}–${max} characters.`
				: `${label} must be at most ${max} characters.`;
}

export function validateLogin(input: { email: string; password: string }): Errors {
	const errors: Errors = {};
	if (!EMAIL.test(input.email.trim())) errors.email = 'Enter a valid email address.';
	if (!input.password) errors.password = 'Password is required.';
	return errors;
}

export function validateRegister(input: {
	email: string;
	password: string;
	displayName: string;
}): Errors {
	const errors: Errors = {};
	const email = input.email.trim();
	if (!EMAIL.test(email)) errors.email = 'Enter a valid email address.';
	else if (email.length > 254) errors.email = 'Email must be at most 254 characters.';

	const pw = input.password;
	if (pw.length < 8 || pw.length > 100) errors.password = 'Password must be 8–100 characters.';
	else if (!/[A-Za-z]/.test(pw) || !/\d/.test(pw))
		errors.password = 'Password needs at least one letter and one digit.';

	length(errors, 'displayName', input.displayName, 1, 80, 'Name');
	return errors;
}

export function validateProfile(input: { displayName: string; timezone: string }): Errors {
	const errors: Errors = {};
	length(errors, 'displayName', input.displayName, 1, 80, 'Name');
	if (!input.timezone.trim()) errors.timezone = 'Pick a timezone.';
	else if (input.timezone.length > 64) errors.timezone = 'Timezone is too long.';
	return errors;
}

export function validateSchedule(schedule: HabitSchedule): Errors {
	const errors: Errors = {};
	if (schedule.frequencyType === 'SpecificDays' && !(schedule.daysOfWeek?.length ?? 0))
		errors.daysOfWeek = 'Pick at least one day.';
	if (schedule.frequencyType === 'TimesPerWeek') {
		const n = schedule.timesPerWeek;
		if (!Number.isInteger(n) || (n as number) < 1 || (n as number) > 7)
			errors.timesPerWeek = 'Times per week must be a whole number from 1 to 7.';
	}
	if (schedule.preferredTime && !TIME.test(schedule.preferredTime))
		errors.preferredTime = 'Use a time like 07:00.';
	return errors;
}

export interface HabitFormInput {
	name: string;
	description: string;
	category: string;
	targetValue: number | null;
	targetUnit: string;
	startDate?: string;
}

export function validateHabit(input: HabitFormInput, today: string): Errors {
	const errors: Errors = {};
	length(errors, 'name', input.name, 1, 80, 'Name');
	length(errors, 'description', input.description, 0, 500, 'Description');
	if (!input.category) errors.category = 'Pick a category.';

	const hasValue = input.targetValue !== null && !Number.isNaN(input.targetValue);
	const hasUnit = !!input.targetUnit;
	if (hasValue !== hasUnit) errors.target = 'Give both a target amount and a unit, or neither.';
	else if (hasValue && (input.targetValue as number) <= 0)
		errors.target = 'Target must be greater than 0.';
	else if (hasUnit && !(TARGET_UNITS as readonly string[]).includes(input.targetUnit))
		errors.target = 'Unit must be km, minutes or steps.';

	if (input.startDate) {
		if (!isDay(input.startDate)) errors.startDate = 'Enter a valid date.';
		else if (input.startDate > today) errors.startDate = 'Start date cannot be in the future.';
		else if (input.startDate < addDays(today, -60))
			errors.startDate = 'Start date can be at most 60 days back.';
	}
	return errors;
}

export function validateLogDate(date: string, startDate: string, today: string): Errors {
	const errors: Errors = {};
	if (!isDay(date)) errors.date = 'Enter a valid date.';
	else if (date > today) errors.date = 'You can only log today or earlier.';
	else if (date < startDate) errors.date = 'That is before the habit started.';
	return errors;
}

export function validateCommunity(input: { name: string; description: string }): Errors {
	const errors: Errors = {};
	length(errors, 'name', input.name, 3, 80, 'Name');
	length(errors, 'description', input.description, 0, 500, 'Description');
	return errors;
}

export function validateInviteCode(code: string): Errors {
	const text = code.trim();
	if (!text) return { inviteCode: 'Enter the invite code.' };
	if (text.length < 4 || text.length > 12 || !/^[A-Za-z0-9]+$/.test(text))
		return { inviteCode: 'Invite codes are 4–12 letters and digits.' };
	return {};
}

export interface ChallengeFormInput {
	name: string;
	description: string;
	category: string;
	startDate: string;
	endDate: string;
	targetDays: number | null;
}

export function validateChallenge(input: ChallengeFormInput): Errors {
	const errors: Errors = {};
	length(errors, 'name', input.name, 3, 80, 'Name');
	length(errors, 'description', input.description, 0, 500, 'Description');
	if (!input.category) errors.category = 'Pick a category.';
	if (!isDay(input.startDate)) errors.startDate = 'Enter a start date.';
	if (!isDay(input.endDate)) errors.endDate = 'Enter an end date.';
	else if (isDay(input.startDate) && input.endDate < input.startDate)
		errors.endDate = 'End date must be on or after the start date.';

	const days = daysInclusive(input.startDate, input.endDate);
	const target = input.targetDays;
	if (target === null || !Number.isInteger(target) || target < 1)
		errors.targetDays = 'Target days must be a whole number of at least 1.';
	else if (days > 0 && target > days)
		errors.targetDays = `Target days can be at most ${days} (the days in the challenge).`;
	return errors;
}

export function validateSimulate(input: {
	distance: number | null;
	durationMinutes: number | null;
	steps: number | null;
}): Errors {
	const errors: Errors = {};
	const range = (field: string, value: number | null, max: number, label: string) => {
		if (value !== null && (Number.isNaN(value) || value < 0 || value > max))
			errors[field] = `${label} must be between 0 and ${max}.`;
	};
	range('distance', input.distance, 1000, 'Distance');
	range('durationMinutes', input.durationMinutes, 1440, 'Duration');
	range('steps', input.steps, 1_000_000, 'Steps');
	return errors;
}

export function hasErrors(errors: Errors): boolean {
	return Object.keys(errors).length > 0;
}
