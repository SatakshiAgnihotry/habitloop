<script lang="ts">
	import { untrack } from 'svelte';
	import { resolve } from '$app/paths';
	import { describeSchedule } from '@habitloop/ui';
	import ErrorMessage from '$lib/components/ErrorMessage.svelte';
	import HlRecommendationCard from '$lib/components/stencil/HlRecommendationCard.svelte';
	import { formatDateTime } from '$lib/dates';
	import { community } from '$lib/state/community.svelte';
	import { dashboard } from '$lib/state/dashboard.svelte';
	import { habits } from '$lib/state/habits.svelte';
	import { notices } from '$lib/state/notices.svelte';
	import { recommendations } from '$lib/state/recommendations.svelte';
	import { session } from '$lib/state/session.svelte';

	let loading = $state(true);
	let loadError = $state<unknown>(null);
	let showHistory = $state(false);

	async function refresh() {
		loading = true;
		loadError = null;
		try {
			await recommendations.refresh();
		} catch (error) {
			loadError = error;
		} finally {
			loading = false;
		}
	}

	$effect(() => {
		untrack(refresh);
	});

	$effect(() => {
		if (showHistory) untrack(() => recommendations.loadHistory().catch((e) => (loadError = e)));
	});

	async function accept(id: string) {
		try {
			const r = await recommendations.accept(id);
			if (r.proposedChange && r.habitName) {
				notices.success(`${r.habitName} is now: ${describeSchedule(r.proposedChange.schedule)}.`);
				await habits.load().catch(() => {});
			} else if (r.type === 'Community') {
				notices.success('You joined the community. Find it in the switcher at the top.');
				await community.load().catch(() => {});
			} else {
				notices.success('You joined the challenge. Link a habit so it counts.');
			}
			void dashboard.refresh();
		} catch (error) {
			notices.error(error);
		}
	}

	async function dismiss(id: string) {
		try {
			await recommendations.dismiss(id);
			notices.success("Dismissed. It won't be suggested again for 7 days.");
		} catch (error) {
			notices.error(error);
		}
	}
</script>

<svelte:head><title>Suggestions · HabitLoop</title></svelte:head>

<div class="page-header">
	<div>
		<h1>Suggestions</h1>
		<p>
			Simple rules look at your history. Every suggestion says why. Nothing changes until you
			accept.
		</p>
	</div>
	<button class="btn-secondary" disabled={loading} onclick={refresh}>
		{loading ? 'Checking…' : 'Check again'}
	</button>
</div>

<ErrorMessage error={loadError} />

<section aria-label="Habit suggestions">
	<h2>Timing and frequency</h2>
	{#if recommendations.loaded && recommendations.forHabits.length === 0}
		<p class="muted">
			No changes to suggest. After a week or two of logs HabitLoop can spot a better time or day.
		</p>
	{/if}
	<div class="grid">
		{#each recommendations.forHabits as r (r.id)}
			<HlRecommendationCard
				recommendation={r}
				busy={recommendations.busyId === r.id}
				onaccept={accept}
				ondismiss={dismiss}
			/>
		{/each}
	</div>
</section>

<section aria-label="Challenges you may like">
	<h2>Challenges you may like</h2>
	<p class="muted small">
		Based on your <a href={resolve('/profile')}>interests</a> and your habits' categories.
	</p>
	{#if recommendations.loaded && recommendations.forInterests.length === 0}
		<p class="muted">Nothing new right now.</p>
	{/if}
	<div class="grid">
		{#each recommendations.forInterests as r (r.id)}
			<HlRecommendationCard
				recommendation={r}
				busy={recommendations.busyId === r.id}
				onaccept={accept}
				ondismiss={dismiss}
			/>
		{/each}
	</div>
</section>

<section>
	<label class="toggle">
		<input type="checkbox" bind:checked={showHistory} /> Show accepted and dismissed
	</label>
	{#if showHistory}
		{#if recommendations.history.length === 0}
			<p class="muted">Nothing answered yet.</p>
		{:else}
			<div class="table-wrap">
				<table class="data">
					<thead><tr><th>Suggestion</th><th>Answer</th><th>When</th></tr></thead>
					<tbody>
						{#each recommendations.history as r (r.id)}
							<tr>
								<td>{r.title}</td>
								<td>
									<span class="chip" class:good={r.status === 'Accepted'}>{r.status}</span>
								</td>
								<td>{formatDateTime(r.respondedAt, session.timezone)}</td>
							</tr>
						{/each}
					</tbody>
				</table>
			</div>
		{/if}
	{/if}
</section>

<style>
	.toggle {
		display: flex;
		align-items: center;
		gap: 8px;
		margin-bottom: 12px;
	}
</style>
