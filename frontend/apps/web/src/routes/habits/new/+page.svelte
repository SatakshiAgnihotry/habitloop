<script lang="ts">
	import { goto } from '$app/navigation';
	import { resolve } from '$app/paths';
	import { habits as habitsApi } from '$lib/api/habitloop';
	import HabitForm from '$lib/components/HabitForm.svelte';
	import { todayIn } from '$lib/dates';
	import { habits } from '$lib/state/habits.svelte';
	import { notices } from '$lib/state/notices.svelte';
	import { session } from '$lib/state/session.svelte';
	import type { CreateHabitRequest } from '$lib/types';

	const today = $derived(todayIn(session.timezone));

	async function create(request: CreateHabitRequest) {
		const habit = await habitsApi.create(request);
		habits.upsert(habit);
		notices.success(`Habit "${habit.name}" created.`);
		await goto(resolve('/habits/[id]', { id: habit.id }));
	}
</script>

<svelte:head><title>New habit · HabitLoop</title></svelte:head>

<div class="page-header">
	<div>
		<h1>New habit</h1>
		<p>What do you want to do, and how often?</p>
	</div>
</div>

<div class="card narrow">
	<HabitForm {today} onsubmit={create} oncancel={() => goto(resolve('/habits'))} />
</div>

<style>
	.narrow {
		max-width: 720px;
	}
</style>
