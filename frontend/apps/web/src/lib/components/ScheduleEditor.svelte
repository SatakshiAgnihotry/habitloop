<script lang="ts">
	import { WEEKDAYS, shortDay } from '@habitloop/ui';
	import type { ScheduleDraft } from '$lib/schedule';
	import type { Errors } from '$lib/validation';

	let {
		draft = $bindable(),
		errors = {},
		showErrors = false,
		idPrefix = 'schedule'
	}: {
		draft: ScheduleDraft;
		errors?: Errors;
		showErrors?: boolean;
		idPrefix?: string;
	} = $props();

	const types = [
		{ value: 'Daily', label: 'Every day' },
		{ value: 'SpecificDays', label: 'On certain days' },
		{ value: 'TimesPerWeek', label: 'A number of times a week' }
	] as const;

	function toggleDay(day: string) {
		draft.daysOfWeek = draft.daysOfWeek.includes(day)
			? draft.daysOfWeek.filter((d) => d !== day)
			: [...draft.daysOfWeek, day];
	}
</script>

<fieldset class="schedule">
	<legend>How often?</legend>
	<div class="types" role="radiogroup" aria-label="Frequency">
		{#each types as type (type.value)}
			<label class="type">
				<input
					type="radio"
					name="{idPrefix}-frequency"
					value={type.value}
					bind:group={draft.frequencyType}
				/>
				{type.label}
			</label>
		{/each}
	</div>

	{#if draft.frequencyType === 'SpecificDays'}
		<div class="days" role="group" aria-label="Days of the week">
			{#each WEEKDAYS as day (day)}
				<button
					type="button"
					class="day"
					class:on={draft.daysOfWeek.includes(day)}
					aria-pressed={draft.daysOfWeek.includes(day)}
					aria-label={day}
					onclick={() => toggleDay(day)}
				>
					{shortDay(day)}
				</button>
			{/each}
		</div>
		{#if showErrors && errors.daysOfWeek}<p class="error">{errors.daysOfWeek}</p>{/if}
	{:else if draft.frequencyType === 'TimesPerWeek'}
		<label class="field inline">
			<span>Times per week</span>
			<input type="number" min="1" max="7" step="1" bind:value={draft.timesPerWeek} />
		</label>
		{#if showErrors && errors.timesPerWeek}<p class="error">{errors.timesPerWeek}</p>{/if}
	{/if}

	<label class="field inline">
		<span>Preferred time <span class="hint">(optional)</span></span>
		<input type="time" bind:value={draft.preferredTime} />
		{#if draft.preferredTime}
			<button type="button" class="btn-ghost btn-small" onclick={() => (draft.preferredTime = '')}>
				No set time
			</button>
		{/if}
	</label>
	{#if showErrors && errors.preferredTime}<p class="error">{errors.preferredTime}</p>{/if}
</fieldset>

<style>
	.schedule {
		display: flex;
		flex-direction: column;
		gap: 12px;
	}

	.types {
		display: flex;
		flex-wrap: wrap;
		gap: 8px 18px;
	}

	.type {
		display: flex;
		align-items: center;
		gap: 6px;
		font-weight: 500;
	}

	.days {
		display: flex;
		flex-wrap: wrap;
		gap: 6px;
	}

	.day {
		background: var(--color-surface);
		color: var(--color-text);
		border-color: var(--color-border);
		padding: 6px 12px;
		min-width: 52px;
		justify-content: center;
	}

	.day.on {
		background: var(--color-primary);
		color: #fff;
		border-color: var(--color-primary);
	}

	.inline {
		flex-direction: row;
		align-items: center;
		flex-wrap: wrap;
		gap: 10px;
	}

	.inline input[type='number'] {
		width: 80px;
	}
</style>
