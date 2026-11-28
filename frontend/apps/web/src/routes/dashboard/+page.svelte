<script lang="ts">
	import { untrack } from 'svelte';
	import { resolve } from '$app/paths';
	import { describeSchedule } from '@habitloop/ui';
	import type { ChartPoint } from '@habitloop/ui';
	import ErrorMessage from '$lib/components/ErrorMessage.svelte';
	import HlActivitySummary from '$lib/components/stencil/HlActivitySummary.svelte';
	import HlChartWidget from '$lib/components/stencil/HlChartWidget.svelte';
	import HlRecommendationCard from '$lib/components/stencil/HlRecommendationCard.svelte';
	import HlStreakBadge from '$lib/components/stencil/HlStreakBadge.svelte';
	import { formatDay, weekdayOf } from '$lib/dates';
	import { dashboard, POLL_INTERVAL_MS } from '$lib/state/dashboard.svelte';
	import { habits } from '$lib/state/habits.svelte';
	import { notices } from '$lib/state/notices.svelte';
	import { recommendations } from '$lib/state/recommendations.svelte';
	import { session } from '$lib/state/session.svelte';
	import type { LogStatus, TodayItem } from '$lib/types';

	$effect(() => untrack(() => dashboard.start()));
	$effect(() => {
		if (!habits.loaded) untrack(() => habits.load().catch(() => {}));
	});

	const planned = $derived(dashboard.today?.items.filter((i) => i.isScheduledToday) ?? []);
	const notPlanned = $derived(dashboard.today?.items.filter((i) => !i.isScheduledToday) ?? []);
	const doneToday = $derived(planned.filter((i) => i.status === 'Done').length);

	function stats(habitId: string) {
		return dashboard.summary?.habits.find((h) => h.habitId === habitId);
	}

	function streakUnit(habitId: string): 'days' | 'weeks' {
		return habits.byId(habitId)?.schedule.frequencyType === 'TimesPerWeek' ? 'weeks' : 'days';
	}

	const last30: ChartPoint[] = $derived(
		(dashboard.summary?.last30Days ?? []).map((d) => ({
			label: formatDay(d.date).split(' ')[0],
			value: d.done,
			target: d.scheduled,
			title: `${formatDay(d.date)}: ${d.done} of ${d.scheduled} done`
		}))
	);

	async function log(item: TodayItem, status: LogStatus) {
		try {
			await dashboard.log(item.habitId, status);
			notices.success(`${item.name}: ${status}`);
		} catch (error) {
			notices.error(error);
		}
	}

	async function accept(id: string) {
		try {
			const r = await recommendations.accept(id);
			notices.success(`Done: ${r.title.replace(/\?$/, '')}`);
			await dashboard.refresh();
			if (r.habitId) await habits.load().catch(() => {});
		} catch (error) {
			notices.error(error);
		}
	}

	async function dismiss(id: string) {
		try {
			await recommendations.dismiss(id);
			await dashboard.refresh();
		} catch (error) {
			notices.error(error);
		}
	}
</script>

<svelte:head><title>Dashboard · HabitLoop</title></svelte:head>

{#snippet habitRow(item: TodayItem)}
	{@const s = stats(item.habitId)}
	<li class="habit" data-testid="today-item" data-habit={item.name}>
		<div class="habit-text">
			<a class="name" href={resolve('/habits/[id]', { id: item.habitId })}>{item.name}</a>
			<div class="meta">
				<span class="chip">{item.category}</span>
				{#if item.preferredTime}<span class="muted small">⏰ {item.preferredTime}</span>{/if}
				{#if item.weekProgress}
					<span class="chip info" title="Done this week">
						{item.weekProgress.done}/{item.weekProgress.target} this week
					</span>
				{/if}
				{#if item.source === 'Wearable'}
					<span class="chip info source" title="Logged by your wearable">⌚ Wearable</span>
				{/if}
			</div>
		</div>
		{#if s}
			<HlStreakBadge
				current={s.currentStreak}
				longest={s.longestStreak}
				unit={streakUnit(item.habitId)}
			/>
		{/if}
		<div class="actions" role="group" aria-label="Log {item.name}">
			<button
				class="log done"
				class:on={item.status === 'Done'}
				aria-pressed={item.status === 'Done'}
				disabled={dashboard.busyHabitId === item.habitId}
				onclick={() => log(item, 'Done')}
			>
				✓ Done
			</button>
			<button
				class="log missed"
				class:on={item.status === 'Missed'}
				aria-pressed={item.status === 'Missed'}
				disabled={dashboard.busyHabitId === item.habitId}
				onclick={() => log(item, 'Missed')}
			>
				✕ Missed
			</button>
		</div>
	</li>
{/snippet}

<div class="page-header">
	<div>
		<h1>Hi {session.user?.displayName ?? ''} 👋</h1>
		<p>
			{#if dashboard.today}
				{weekdayOf(dashboard.today.date)}, {formatDay(dashboard.today.date, true)} · {doneToday} of {planned.length}
				planned habits done
			{:else}
				Loading today…
			{/if}
		</p>
	</div>
	<div class="refresh small muted">
		{#if dashboard.updatedAt}
			<span aria-live="polite">Updated {dashboard.updatedAt.toLocaleTimeString()}</span> · refreshes
			every
			{POLL_INTERVAL_MS / 1000} s
		{/if}
		<button class="btn-ghost btn-small" onclick={() => dashboard.refresh()}>Refresh</button>
	</div>
</div>

{#if dashboard.error}
	<ErrorMessage error={dashboard.error} />
{/if}

<section>
	<HlActivitySummary summary={dashboard.summary?.overall} />
</section>

<section class="two-col">
	<div class="stack">
		<div class="card">
			<h2>Today</h2>
			{#if dashboard.today && dashboard.today.items.length === 0}
				<div class="empty">
					<h3>No habits yet</h3>
					<p>Create one and it shows up here every day it's planned.</p>
					<a class="button" href={resolve('/habits/new')}>Create a habit</a>
				</div>
			{:else if planned.length === 0 && dashboard.today}
				<p class="muted">Nothing planned today. Enjoy the rest day!</p>
			{/if}
			<ul class="habits" aria-label="Planned today">
				{#each planned as item (item.habitId)}
					{@render habitRow(item)}
				{/each}
			</ul>
			{#if notPlanned.length > 0}
				<details>
					<summary>Not planned today ({notPlanned.length})</summary>
					<ul class="habits" aria-label="Not planned today">
						{#each notPlanned as item (item.habitId)}
							{@render habitRow(item)}
						{/each}
					</ul>
				</details>
			{/if}
		</div>

		<div class="card">
			<HlChartWidget
				heading="Last 30 days: done vs planned"
				points={last30}
				maxLabels={6}
				emptyText="Log a few days to see your chart."
			/>
		</div>

		{#if dashboard.summary && dashboard.summary.habits.length > 0}
			<div class="card">
				<h2>Streaks</h2>
				<div class="table-wrap">
					<table class="data">
						<thead>
							<tr>
								<th>Habit</th><th>Streak</th><th class="wide-only">Done (30 days)</th><th>
									Done %
								</th>
							</tr>
						</thead>
						<tbody>
							{#each dashboard.summary.habits as h (h.habitId)}
								<tr>
									<td>
										<a href={resolve('/habits/[id]', { id: h.habitId })}>{h.name}</a>
										{#if habits.byId(h.habitId)}
											<div class="muted small wide-only">
												{describeSchedule(habits.byId(h.habitId)?.schedule)}
											</div>
										{/if}
									</td>
									<td>
										<HlStreakBadge
											current={h.currentStreak}
											longest={h.longestStreak}
											unit={streakUnit(h.habitId)}
											showLongest
										/>
									</td>
									<td class="wide-only">{h.doneLast30d} / {h.scheduledLast30d}</td>
									<td>{h.completionPct30d.toFixed(0)}%</td>
								</tr>
							{/each}
						</tbody>
					</table>
				</div>
			</div>
		{/if}
	</div>

	<aside class="stack" aria-label="Suggestions">
		<div class="row between">
			<h2>Suggestions</h2>
			<a href={resolve('/recommendations')} class="small">See all</a>
		</div>
		{#if dashboard.suggestions.length === 0}
			<p class="muted small">
				No new suggestions. They appear as HabitLoop learns your routine (after about a week of
				logs).
			</p>
		{/if}
		{#each dashboard.suggestions.slice(0, 3) as r (r.id)}
			<HlRecommendationCard
				recommendation={r}
				busy={recommendations.busyId === r.id}
				onaccept={accept}
				ondismiss={dismiss}
			/>
		{/each}
		<div class="card tip small">
			<strong>⌚ Wearable</strong>
			<p class="muted">
				A workout from the <a href={resolve('/integrations')}>Mock Wearable</a> ticks the matching habit
				here within seconds.
			</p>
		</div>
	</aside>
</section>

<style>
	.refresh {
		display: flex;
		align-items: center;
		gap: 6px;
		flex-wrap: wrap;
	}

	.habits {
		list-style: none;
		padding: 0;
		margin: 0;
	}

	.habit {
		display: flex;
		align-items: center;
		flex-wrap: wrap;
		gap: 10px 14px;
		padding: 12px 0;
		border-bottom: 1px solid var(--color-border);
	}

	.habit:last-child {
		border-bottom: none;
	}

	.habit-text {
		flex: 1 1 200px;
		min-width: 0;
	}

	.name {
		font-weight: 600;
		color: var(--color-heading);
	}

	.meta {
		display: flex;
		flex-wrap: wrap;
		align-items: center;
		gap: 6px;
		margin-top: 2px;
	}

	.actions {
		display: flex;
		gap: 6px;
	}

	.log {
		background: var(--color-surface);
		color: var(--color-text);
		border-color: var(--color-border);
		padding: 6px 12px;
		font-size: 0.9rem;
	}

	.log.done.on {
		background: var(--color-success);
		border-color: var(--color-success);
		color: #fff;
	}

	.log.missed.on {
		background: var(--color-danger);
		border-color: var(--color-danger);
		color: #fff;
	}

	.log:hover:not(.on) {
		background: var(--color-surface-alt);
	}

	details {
		margin-top: 12px;
	}

	summary {
		cursor: pointer;
		color: var(--color-text-muted);
		font-weight: 500;
	}

	.between {
		justify-content: space-between;
	}

	.between h2 {
		margin: 0;
	}

	.tip p {
		margin: 4px 0 0;
	}
</style>
