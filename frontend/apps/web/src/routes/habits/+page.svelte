<script lang="ts">
	import { untrack } from 'svelte';
	import { resolve } from '$app/paths';
	import { describeSchedule } from '@habitloop/ui';
	import { analytics } from '$lib/api/habitloop';
	import ErrorMessage from '$lib/components/ErrorMessage.svelte';
	import HlStreakBadge from '$lib/components/stencil/HlStreakBadge.svelte';
	import { habits } from '$lib/state/habits.svelte';
	import type { Summary } from '$lib/types';

	let showArchived = $state(false);
	let loadError = $state<unknown>(null);
	let summary = $state<Summary | null>(null);

	$effect(() => {
		untrack(() => {
			habits.load().catch((error) => (loadError = error));
			analytics
				.summary()
				.then((s) => (summary = s))
				.catch(() => {
				});
		});
	});

	const shown = $derived(showArchived ? habits.items : habits.active);
	const archivedCount = $derived(habits.items.length - habits.active.length);
</script>

<svelte:head><title>Habits · HabitLoop</title></svelte:head>

<div class="page-header">
	<div>
		<h1>Your habits</h1>
		<p>Private to you. Link them to challenges to count for your community.</p>
	</div>
	<a class="button" href={resolve('/habits/new')}>+ New habit</a>
</div>

<ErrorMessage error={loadError} />

{#if habits.loaded && habits.items.length === 0}
	<div class="card empty">
		<h3>No habits yet</h3>
		<p>Start with something small, like a 10-minute walk.</p>
		<a class="button" href={resolve('/habits/new')}>Create your first habit</a>
	</div>
{:else}
	<div class="grid">
		{#each shown as habit (habit.id)}
			{@const s = summary?.habits.find((h) => h.habitId === habit.id)}
			<a
				class="card habit"
				class:archived={habit.isArchived}
				href={resolve('/habits/[id]', { id: habit.id })}
			>
				<div class="row between">
					<span class="chip">{habit.category}</span>
					{#if habit.isArchived}
						<span class="chip">Archived</span>
					{:else if s}
						<HlStreakBadge
							current={s.currentStreak}
							unit={habit.schedule.frequencyType === 'TimesPerWeek' ? 'weeks' : 'days'}
						/>
					{/if}
				</div>
				<h3>{habit.name}</h3>
				<p class="muted small">{describeSchedule(habit.schedule)}</p>
				<p class="small">
					{#if habit.targetValue}🎯 {habit.targetValue} {habit.targetUnit} per session{/if}
					{#if habit.linkedChallenges.length}
						· 🏆 {habit.linkedChallenges.length} challenge{habit.linkedChallenges.length > 1
							? 's'
							: ''}
					{/if}
				</p>
				{#if s}
					<p class="muted small">{s.completionPct30d.toFixed(0)}% done in the last 30 days</p>
				{/if}
			</a>
		{/each}
	</div>
	{#if archivedCount > 0}
		<label class="toggle small">
			<input type="checkbox" bind:checked={showArchived} /> Show archived habits ({archivedCount})
		</label>
	{/if}
{/if}

<style>
	.habit {
		display: flex;
		flex-direction: column;
		gap: 6px;
		color: inherit;
		transition: transform 0.15s ease;
	}

	.habit:hover {
		text-decoration: none;
		transform: translateY(-2px);
	}

	.habit h3,
	.habit p {
		margin: 0;
	}

	.archived {
		opacity: 0.65;
	}

	.between {
		justify-content: space-between;
	}

	.toggle {
		display: flex;
		align-items: center;
		gap: 8px;
		margin-top: 16px;
	}
</style>
