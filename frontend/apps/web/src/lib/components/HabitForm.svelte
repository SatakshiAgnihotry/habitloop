<script lang="ts">
	import { untrack } from 'svelte';
	import { draftFromSchedule, scheduleFromDraft } from '$lib/schedule';
	import { ACTIVITY_CATEGORIES, TARGET_UNITS } from '$lib/types';
	import type { CreateHabitRequest, Habit, TargetUnit } from '$lib/types';
	import { addDays } from '$lib/dates';
	import { hasErrors, validateHabit, validateSchedule } from '$lib/validation';
	import ErrorMessage from './ErrorMessage.svelte';
	import ScheduleEditor from './ScheduleEditor.svelte';

	let {
		initial = null,
		mode = 'create',
		today,
		submitLabel = 'Create habit',
		onsubmit,
		oncancel
	}: {
		initial?: Habit | null;
		mode?: 'create' | 'edit';
		today: string;
		submitLabel?: string;
		onsubmit: (request: CreateHabitRequest) => Promise<void>;
		oncancel?: () => void;
	} = $props();

	let name = $state(untrack(() => initial?.name ?? ''));
	let description = $state(untrack(() => initial?.description ?? ''));
	let category = $state<string>(untrack(() => initial?.category ?? 'Running'));
	let targetValue = $state<number | null>(untrack(() => initial?.targetValue ?? null));
	let targetUnit = $state<string>(untrack(() => initial?.targetUnit ?? ''));
	let draft = $state(untrack(() => draftFromSchedule(initial?.schedule)));
	let startedEarlier = $state(false);
	let startDate = $state('');

	let submitted = $state(false);
	let saving = $state(false);
	let serverError = $state<unknown>(null);

	const schedule = $derived(scheduleFromDraft(draft));
	const errors = $derived({
		...validateHabit(
			{
				name,
				description,
				category,
				targetValue: targetValue === null || Number.isNaN(targetValue) ? null : targetValue,
				targetUnit,
				startDate: mode === 'create' && startedEarlier ? startDate : undefined
			},
			today
		),
		...(mode === 'create' ? validateSchedule(schedule) : {})
	});

	async function submit(event: SubmitEvent) {
		event.preventDefault();
		submitted = true;
		if (hasErrors(errors)) return;
		saving = true;
		serverError = null;
		try {
			const hasTarget = targetValue !== null && !Number.isNaN(targetValue) && targetUnit;
			await onsubmit({
				name: name.trim(),
				description: description.trim() || null,
				category: category as CreateHabitRequest['category'],
				schedule,
				targetValue: hasTarget ? targetValue : null,
				targetUnit: hasTarget ? (targetUnit as TargetUnit) : null,
				startDate: mode === 'create' && startedEarlier && startDate ? startDate : null
			});
		} catch (error) {
			serverError = error;
		} finally {
			saving = false;
		}
	}
</script>

<form class="stack habit-form" onsubmit={submit} novalidate>
	<label class="field">
		<span>Name</span>
		<input type="text" bind:value={name} placeholder="Morning Run" maxlength="80" />
	</label>
	{#if submitted && errors.name}<p class="error">{errors.name}</p>{/if}

	<label class="field">
		<span>Description <span class="hint">(optional)</span></span>
		<textarea rows="2" bind:value={description} maxlength="500"></textarea>
	</label>
	{#if submitted && errors.description}<p class="error">{errors.description}</p>{/if}

	<div class="row two">
		<label class="field">
			<span>Category</span>
			<select bind:value={category}>
				{#each ACTIVITY_CATEGORIES as c (c)}
					<option value={c}>{c}</option>
				{/each}
			</select>
			<span class="hint">A wearable workout logs the habit with the same category.</span>
		</label>

		<div class="field">
			<span>Target per session <span class="hint">(optional)</span></span>
			<div class="row target">
				<input
					type="number"
					min="0"
					step="any"
					bind:value={targetValue}
					aria-label="Target amount"
					placeholder="5"
				/>
				<select bind:value={targetUnit} aria-label="Target unit">
					<option value="">no target</option>
					{#each TARGET_UNITS as unit (unit)}
						<option value={unit}>{unit}</option>
					{/each}
				</select>
			</div>
			<span class="hint">A wearable workout below the target doesn't count.</span>
		</div>
	</div>
	{#if submitted && errors.target}<p class="error">{errors.target}</p>{/if}

	{#if mode === 'create'}
		<ScheduleEditor bind:draft {errors} showErrors={submitted} />

		<label class="check">
			<input type="checkbox" bind:checked={startedEarlier} />
			I started this habit earlier (so I can tick past days)
		</label>
		{#if startedEarlier}
			<label class="field">
				<span>First day</span>
				<input type="date" bind:value={startDate} min={addDays(today, -60)} max={today} />
				<span class="hint">Up to 60 days back.</span>
			</label>
			{#if submitted && errors.startDate}<p class="error">{errors.startDate}</p>{/if}
		{/if}
	{/if}

	<ErrorMessage error={serverError} />

	<div class="row">
		<button type="submit" disabled={saving}>{saving ? 'Saving…' : submitLabel}</button>
		{#if oncancel}
			<button type="button" class="btn-secondary" onclick={oncancel}>Cancel</button>
		{/if}
	</div>
</form>

<style>
	.two {
		align-items: flex-start;
		gap: 16px;
	}

	.two > .field {
		flex: 1 1 240px;
	}

	.target input {
		width: 110px;
	}

	.check {
		display: flex;
		align-items: center;
		gap: 8px;
	}
</style>
