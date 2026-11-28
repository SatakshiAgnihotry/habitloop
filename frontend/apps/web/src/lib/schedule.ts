import { sortDays } from '@habitloop/ui';
import type { HabitSchedule } from './types';

export interface ScheduleDraft {
	frequencyType: HabitSchedule['frequencyType'];
	daysOfWeek: string[];
	timesPerWeek: number | null;
	preferredTime: string;
}

export function draftFromSchedule(schedule: HabitSchedule | null | undefined): ScheduleDraft {
	return {
		frequencyType: schedule?.frequencyType ?? 'Daily',
		daysOfWeek: [...(schedule?.daysOfWeek ?? ['Monday', 'Wednesday', 'Friday'])],
		timesPerWeek: schedule?.timesPerWeek ?? 3,
		preferredTime: schedule?.preferredTime ?? ''
	};
}

export function scheduleFromDraft(draft: ScheduleDraft): HabitSchedule {
	return {
		frequencyType: draft.frequencyType,
		daysOfWeek: draft.frequencyType === 'SpecificDays' ? sortDays(draft.daysOfWeek) : null,
		timesPerWeek: draft.frequencyType === 'TimesPerWeek' ? draft.timesPerWeek : null,
		preferredTime: draft.preferredTime ? draft.preferredTime : null
	};
}

export function sameSchedule(a: HabitSchedule, b: HabitSchedule): boolean {
	return (
		a.frequencyType === b.frequencyType &&
		(a.preferredTime ?? null) === (b.preferredTime ?? null) &&
		(a.timesPerWeek ?? null) === (b.timesPerWeek ?? null) &&
		sortDays(a.daysOfWeek ?? []).join() === sortDays(b.daysOfWeek ?? []).join()
	);
}
