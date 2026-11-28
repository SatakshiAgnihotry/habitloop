<script lang="ts">
	import { untrack } from 'svelte';
	import { users } from '$lib/api/habitloop';
	import ErrorMessage from '$lib/components/ErrorMessage.svelte';
	import { browserTimezone, timezoneOptions } from '$lib/dates';
	import { notices } from '$lib/state/notices.svelte';
	import { session } from '$lib/state/session.svelte';
	import { ACTIVITY_CATEGORIES } from '$lib/types';
	import type { ActivityCategory } from '$lib/types';
	import { hasErrors, validateProfile } from '$lib/validation';

	let displayName = $state(untrack(() => session.user?.displayName ?? ''));
	let timezone = $state(untrack(() => session.user?.timezone ?? browserTimezone()));
	let interests = $state<ActivityCategory[]>(untrack(() => [...(session.user?.interests ?? [])]));

	let submitted = $state(false);
	let saving = $state(false);
	let serverError = $state<unknown>(null);

	const errors = $derived(validateProfile({ displayName, timezone }));
	const zones = $derived(timezoneOptions(timezone));
	const browserZone = browserTimezone();

	function toggle(category: ActivityCategory) {
		interests = interests.includes(category)
			? interests.filter((c) => c !== category)
			: [...interests, category];
	}

	async function save(event: SubmitEvent) {
		event.preventDefault();
		submitted = true;
		if (hasErrors(errors)) return;
		saving = true;
		serverError = null;
		try {
			session.setUser(await users.update({ displayName: displayName.trim(), timezone, interests }));
			notices.success('Profile saved.');
		} catch (error) {
			serverError = error;
		} finally {
			saving = false;
		}
	}
</script>

<svelte:head><title>Profile · HabitLoop</title></svelte:head>

<div class="page-header">
	<div>
		<h1>Profile</h1>
		<p>{session.user?.email}</p>
	</div>
</div>

<form class="card stack profile" onsubmit={save} novalidate>
	<label class="field">
		<span>Name</span>
		<input type="text" bind:value={displayName} maxlength="80" />
		<span class="hint">
			Shown on challenge leaderboards. New challenges you join use the new name.
		</span>
	</label>
	{#if submitted && errors.displayName}<p class="error">{errors.displayName}</p>{/if}

	<label class="field">
		<span>Timezone</span>
		<select bind:value={timezone}>
			{#each zones as zone (zone)}
				<option value={zone}>{zone}</option>
			{/each}
		</select>
		<span class="hint">
			Decides when your day starts and ends.
			{#if browserZone !== timezone}
				Your browser says <button
					type="button"
					class="link"
					onclick={() => (timezone = browserZone)}
				>
					{browserZone}
				</button>.
			{/if}
		</span>
	</label>
	{#if submitted && errors.timezone}<p class="error">{errors.timezone}</p>{/if}

	<fieldset>
		<legend>Interests</legend>
		<p class="hint muted small">Used to suggest public challenges and communities you may like.</p>
		<div class="interests">
			{#each ACTIVITY_CATEGORIES as category (category)}
				<button
					type="button"
					class="interest"
					class:on={interests.includes(category)}
					aria-pressed={interests.includes(category)}
					onclick={() => toggle(category)}
				>
					{category}
				</button>
			{/each}
		</div>
	</fieldset>

	<ErrorMessage error={serverError} />
	<div>
		<button type="submit" disabled={saving}>{saving ? 'Saving…' : 'Save profile'}</button>
	</div>
</form>

<style>
	.profile {
		max-width: 640px;
	}

	.interests {
		display: flex;
		flex-wrap: wrap;
		gap: 8px;
		margin-top: 8px;
	}

	.interest {
		background: var(--color-surface);
		color: var(--color-text);
		border-color: var(--color-border);
		border-radius: 999px;
		padding: 5px 12px;
		font-size: 0.9rem;
	}

	.interest.on {
		background: var(--color-primary);
		border-color: var(--color-primary);
		color: #fff;
	}

	.link {
		background: none;
		border: none;
		color: var(--color-primary-dark);
		padding: 0;
		font-weight: 600;
		text-decoration: underline;
	}
</style>
