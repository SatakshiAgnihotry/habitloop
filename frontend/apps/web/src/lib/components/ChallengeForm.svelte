<script lang="ts">
	import { untrack } from 'svelte';
	import { addDays, daysInclusive } from '$lib/dates';
	import { ACTIVITY_CATEGORIES } from '$lib/types';
	import type { CreateChallengeRequest, Visibility } from '$lib/types';
	import { hasErrors, validateChallenge } from '$lib/validation';
	import ErrorMessage from './ErrorMessage.svelte';

	let {
		today,
		defaultCategory = 'Running',
		onsubmit,
		oncancel
	}: {
		today: string;
		defaultCategory?: string | null;
		onsubmit: (request: CreateChallengeRequest) => Promise<void>;
		oncancel?: () => void;
	} = $props();

	let name = $state('');
	let description = $state('');
	let category = $state(untrack(() => defaultCategory || 'Running'));
	let visibility = $state<Visibility>('Public');
	let startDate = $state(untrack(() => today));
	let endDate = $state(untrack(() => addDays(today, 29)));
	let targetDays = $state<number | null>(30);
	let targetEdited = $state(false);
	const rangeDays = $derived(daysInclusive(startDate, endDate));

	$effect(() => {
		if (!targetEdited && rangeDays > 0) targetDays = rangeDays;
	});

	let submitted = $state(false);
	let saving = $state(false);
	let serverError = $state<unknown>(null);
	const errors = $derived(
		validateChallenge({ name, description, category, startDate, endDate, targetDays })
	);

	async function submit(event: SubmitEvent) {
		event.preventDefault();
		submitted = true;
		if (hasErrors(errors)) return;
		saving = true;
		serverError = null;
		try {
			await onsubmit({
				name: name.trim(),
				description: description.trim() || null,
				category: category as CreateChallengeRequest['category'],
				visibility,
				startDate,
				endDate,
				targetDays: targetDays as number
			});
		} catch (error) {
			serverError = error;
		} finally {
			saving = false;
		}
	}
</script>

<form class="card stack" onsubmit={submit} novalidate aria-label="New challenge">
	<h3>New challenge</h3>
	<label class="field">
		<span>Name</span>
		<input type="text" bind:value={name} placeholder="30-day 5K streak" maxlength="80" />
	</label>
	{#if submitted && errors.name}<p class="error">{errors.name}</p>{/if}

	<label class="field">
		<span>Description <span class="hint">(optional)</span></span>
		<textarea rows="2" bind:value={description} maxlength="500"></textarea>
	</label>

	<div class="row fields">
		<label class="field">
			<span>Category</span>
			<select bind:value={category}>
				{#each ACTIVITY_CATEGORIES as c (c)}
					<option value={c}>{c}</option>
				{/each}
			</select>
		</label>
		<label class="field">
			<span>Starts</span>
			<input type="date" bind:value={startDate} />
		</label>
		<label class="field">
			<span>Ends</span>
			<input type="date" bind:value={endDate} min={startDate} />
		</label>
		<label class="field">
			<span>Goal (days)</span>
			<input
				type="number"
				min="1"
				max={rangeDays || undefined}
				bind:value={targetDays}
				oninput={() => (targetEdited = true)}
			/>
		</label>
	</div>
	{#if submitted && (errors.startDate || errors.endDate || errors.targetDays || errors.category)}
		<p class="error">
			{errors.startDate ?? errors.endDate ?? errors.targetDays ?? errors.category}
		</p>
	{/if}

	<fieldset>
		<legend>Who can join?</legend>
		<label class="radio">
			<input type="radio" name="challenge-visibility" value="Public" bind:group={visibility} /> Public:
			any community member
		</label>
		<label class="radio">
			<input type="radio" name="challenge-visibility" value="Private" bind:group={visibility} /> Private:
			only people you invite
		</label>
	</fieldset>

	<ErrorMessage error={serverError} />
	<div class="row">
		<button type="submit" disabled={saving}>{saving ? 'Creating…' : 'Create challenge'}</button>
		{#if oncancel}<button type="button" class="btn-secondary" onclick={oncancel}>
				Cancel
			</button>{/if}
	</div>
</form>

<style>
	h3 {
		margin: 0;
	}

	.fields {
		align-items: flex-start;
	}

	.fields .field {
		flex: 1 1 140px;
	}

	.radio {
		display: flex;
		align-items: center;
		gap: 8px;
		margin: 4px 0;
	}
</style>
