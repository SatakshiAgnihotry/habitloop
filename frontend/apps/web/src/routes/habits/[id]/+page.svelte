<script lang="ts">
	import { goto, invalidate } from '$app/navigation';
	import { resolve } from '$app/paths';
	import { describeSchedule } from '@habitloop/ui';
	import type { ChartPoint } from '@habitloop/ui';
	import { habits as habitsApi } from '$lib/api/habitloop';
	import HabitForm from '$lib/components/HabitForm.svelte';
	import ScheduleEditor from '$lib/components/ScheduleEditor.svelte';
	import HlChartWidget from '$lib/components/stencil/HlChartWidget.svelte';
	import HlStreakBadge from '$lib/components/stencil/HlStreakBadge.svelte';
	import { formatDateTime, formatDay, hourLabel, todayIn } from '$lib/dates';
	import { draftFromSchedule, sameSchedule, scheduleFromDraft } from '$lib/schedule';
	import { community } from '$lib/state/community.svelte';
	import { habits } from '$lib/state/habits.svelte';
	import { notices } from '$lib/state/notices.svelte';
	import { session } from '$lib/state/session.svelte';
	import type { CreateHabitRequest, LogStatus } from '$lib/types';
	import { hasErrors, validateLogDate, validateSchedule } from '$lib/validation';

	let { data } = $props();

	let habit = $derived(data.habit);
	const today = $derived(todayIn(session.timezone));
	const unit = $derived(habit.schedule.frequencyType === 'TimesPerWeek' ? 'weeks' : 'days');
	const reload = () => invalidate(`hl:habit:${habit.id}`);

	let editing = $state(false);
	async function saveDetails(request: CreateHabitRequest) {
		const { name, description, category, targetValue, targetUnit } = request;
		habit = await habitsApi.update(habit.id, {
			name,
			description,
			category,
			targetValue,
			targetUnit
		});
		habits.upsert(habit);
		editing = false;
		notices.success('Habit saved.');
	}

	let draft = $derived(draftFromSchedule(data.habit.schedule));
	let scheduleSubmitted = $state(false);
	let savingSchedule = $state(false);
	const newSchedule = $derived(scheduleFromDraft(draft));
	const scheduleErrors = $derived(validateSchedule(newSchedule));
	const scheduleChanged = $derived(!sameSchedule(newSchedule, habit.schedule));

	async function saveSchedule(event: SubmitEvent) {
		event.preventDefault();
		scheduleSubmitted = true;
		if (hasErrors(scheduleErrors)) return;
		savingSchedule = true;
		try {
			habit = await habitsApi.setSchedule(habit.id, newSchedule);
			habits.upsert(habit);
			notices.success(`Schedule saved: ${describeSchedule(habit.schedule)}.`);
			setTimeout(reload, 1500);
		} catch (error) {
			notices.error(error);
		} finally {
			savingSchedule = false;
		}
	}

	async function archive() {
		if (!confirm(`Archive "${habit.name}"? It stops counting from today. Its history is kept.`))
			return;
		try {
			await habitsApi.archive(habit.id);
			await habits.load().catch(() => {});
			notices.success(`"${habit.name}" archived.`);
			await goto(resolve('/habits'));
		} catch (error) {
			notices.error(error);
		}
	}

	let logDate = $state('');
	let logging = $state(false);
	const logErrors = $derived(validateLogDate(logDate || today, habit.startDate, today));

	async function logDay(status: LogStatus) {
		const date = logDate || today;
		if (hasErrors(logErrors)) return;
		logging = true;
		try {
			await habitsApi.log(habit.id, { date, status });
			notices.success(`${formatDay(date)}: ${status}`);
			await reload();
			setTimeout(reload, 1500); // analytics catches up from the event
		} catch (error) {
			notices.error(error);
		} finally {
			logging = false;
		}
	}

	let linkChoice = $state('');
	let linkBusy = $state(false);
	const challengeName = (challengeId: string) =>
		data.challenges.find((c) => c.id === challengeId)?.name;
	const linkable = $derived(
		data.challenges.filter(
			(c) => c.isParticipant && !habit.linkedChallenges.some((l) => l.challengeId === c.id)
		)
	);

	async function link() {
		if (!linkChoice) return;
		linkBusy = true;
		try {
			habit = await habitsApi.linkChallenge(habit.id, linkChoice);
			habits.upsert(habit);
			notices.success(`Linked to ${challengeName(linkChoice)}.`);
			linkChoice = '';
		} catch (error) {
			notices.error(error);
		} finally {
			linkBusy = false;
		}
	}

	async function unlink(challengeId: string) {
		linkBusy = true;
		try {
			habit = await habitsApi.unlinkChallenge(habit.id, challengeId);
			habits.upsert(habit);
			notices.success('Unlinked.');
		} catch (error) {
			notices.error(error);
		} finally {
			linkBusy = false;
		}
	}

	const trend: ChartPoint[] = $derived(
		(data.stats?.trend ?? []).map((t) => ({
			label: formatDay(t.date).split(' ')[0],
			status: t.status,
			title: `${formatDay(t.date)}: ${t.status === 'NotScheduled' ? 'not planned' : t.status}`
		}))
	);
	const byHour: ChartPoint[] = $derived(
		(data.stats?.byHourOfDay ?? []).map((h) => ({
			label: String(h.hour).padStart(2, '0'),
			value: h.done,
			title: `${hourLabel(h.hour)}: ${h.done} done`
		}))
	);
	const byWeekday: ChartPoint[] = $derived(
		(data.stats?.byWeekday ?? []).map((d) => ({
			label: d.dayOfWeek.slice(0, 3),
			value: d.completionPct,
			title: `${d.dayOfWeek}: ${d.completionPct.toFixed(0)}% (${d.done} done, ${d.missed} missed)`
		}))
	);
	const recentLogs = $derived(
		[...data.logs].sort((a, b) => b.date.localeCompare(a.date)).slice(0, 14)
	);
</script>

<svelte:head><title>{habit.name} · HabitLoop</title></svelte:head>

<div class="page-header">
	<div>
		<p class="small"><a href={resolve('/habits')}>← All habits</a></p>
		<h1>{habit.name}</h1>
		<div class="row">
			<span class="chip">{habit.category}</span>
			<span class="muted" data-testid="habit-schedule">{describeSchedule(habit.schedule)}</span>
			{#if habit.targetValue}<span class="chip info">
					🎯 {habit.targetValue}
					{habit.targetUnit}
				</span>{/if}
			{#if habit.isArchived}<span class="chip warn">Archived</span>{/if}
		</div>
		{#if habit.description}<p class="description">{habit.description}</p>{/if}
	</div>
	{#if !habit.isArchived}
		<div class="row">
			<button class="btn-secondary" onclick={() => (editing = !editing)}>
				{editing ? 'Close editor' : 'Edit'}
			</button>
			<button class="btn-danger" onclick={archive}>Archive</button>
		</div>
	{/if}
</div>

{#if editing}
	<section class="card">
		<h2>Edit details</h2>
		<HabitForm
			initial={habit}
			mode="edit"
			{today}
			submitLabel="Save"
			onsubmit={saveDetails}
			oncancel={() => (editing = false)}
		/>
	</section>
{/if}

<section class="two-col">
	<div class="stack">
		<div class="card">
			<div class="row stats">
				<HlStreakBadge
					current={data.stats?.currentStreak ?? 0}
					longest={data.stats?.longestStreak ?? 0}
					{unit}
					showLongest
				/>
				{#if data.stats}
					<span class="muted">
						{data.stats.completionPct30d.toFixed(0)}% done in the last 30 days
					</span>
				{:else}
					<span class="muted small">Analytics not available right now.</span>
				{/if}
			</div>
			<HlChartWidget
				heading="Last 30 days"
				type="strip"
				points={trend}
				maxLabels={6}
				emptyText="Nothing logged yet."
			/>
		</div>

		<div class="grid charts">
			<div class="card">
				<HlChartWidget
					heading="When you finish it (Done by hour)"
					points={byHour}
					emptyText="Needs Done logs with a real time (today's ticks or wearable workouts)."
				/>
			</div>
			<div class="card">
				<HlChartWidget heading="Completion by weekday" points={byWeekday} max={100} unit="%" />
			</div>
		</div>

		<div class="card">
			<h2>History</h2>
			{#if !habit.isArchived}
				<div class="row log-form">
					<label class="field">
						<span>Day</span>
						<input
							type="date"
							bind:value={logDate}
							min={habit.startDate}
							max={today}
							aria-label="Day to log"
						/>
					</label>
					<button disabled={logging} onclick={() => logDay('Done')}>✓ Done</button>
					<button class="btn-secondary" disabled={logging} onclick={() => logDay('Missed')}>
						✕ Missed
					</button>
					<span class="muted small">Empty = today. Past days you didn't log count as missed.</span>
				</div>
				{#if logDate && logErrors.date}<p class="error">{logErrors.date}</p>{/if}
			{/if}
			{#if recentLogs.length === 0}
				<p class="muted">No logs in the last 30 days.</p>
			{:else}
				<div class="table-wrap">
					<table class="data">
						<thead>
							<tr><th>Day</th><th>Status</th><th>How</th><th>Time</th><th>Amount</th></tr>
						</thead>
						<tbody>
							{#each recentLogs as log (log.id)}
								<tr>
									<td>{formatDay(log.date, true)}</td>
									<td>
										<span
											class="chip"
											class:good={log.status === 'Done'}
											class:bad={log.status === 'Missed'}
										>
											{log.status}
										</span>
									</td>
									<td>{log.source === 'Wearable' ? '⌚ Wearable' : 'By hand'}</td>
									<td>
										{#if log.completedAt}
											{formatDateTime(log.completedAt, session.timezone)}{log.localHour === null
												? ' (estimated)'
												: ''}
										{/if}
									</td>
									<td>{log.value !== null ? `${log.value} ${log.unit}` : ''}</td>
								</tr>
							{/each}
						</tbody>
					</table>
				</div>
			{/if}
		</div>
	</div>

	<aside class="stack">
		<form class="card stack" onsubmit={saveSchedule} aria-label="Schedule">
			<h2>Schedule</h2>
			{#if habit.isArchived}
				<p class="muted">{describeSchedule(habit.schedule)}</p>
			{:else}
				<ScheduleEditor
					bind:draft
					errors={scheduleErrors}
					showErrors={scheduleSubmitted}
					idPrefix="edit"
				/>
				<button type="submit" disabled={!scheduleChanged || savingSchedule}>
					{savingSchedule ? 'Saving…' : 'Save schedule'}
				</button>
			{/if}
		</form>

		<div class="card stack">
			<h2>Challenges</h2>
			<p class="muted small">A linked habit's Done days count on the challenge leaderboard.</p>
			{#if habit.linkedChallenges.length === 0}
				<p class="muted">Not linked to any challenge.</p>
			{:else}
				<ul class="links">
					{#each habit.linkedChallenges as l (l.challengeId)}
						<li>
							{#if challengeName(l.challengeId)}
								<a href={resolve('/challenges/[id]', { id: l.challengeId })}>
									{challengeName(l.challengeId)}
								</a>
							{:else}
								<span class="muted">A challenge in another community</span>
							{/if}
							{#if !habit.isArchived}
								<button
									class="btn-ghost btn-small"
									disabled={linkBusy}
									onclick={() => unlink(l.challengeId)}
								>
									Unlink
								</button>
							{/if}
						</li>
					{/each}
				</ul>
			{/if}
			{#if !habit.isArchived}
				{#if !community.active}
					<p class="small muted">Join a community to link challenges.</p>
				{:else if linkable.length > 0}
					<div class="row">
						<select bind:value={linkChoice} aria-label="Challenge to link">
							<option value="">Pick a challenge you joined…</option>
							{#each linkable as c (c.id)}
								<option value={c.id}>{c.name}</option>
							{/each}
						</select>
						<button class="btn-small" disabled={!linkChoice || linkBusy} onclick={link}>
							Link
						</button>
					</div>
				{:else}
					<p class="small muted">
						No other joined challenges in {community.active.name}.
						<a href={resolve('/challenges')}>Find one</a>
					</p>
				{/if}
			{/if}
		</div>
	</aside>
</section>

<style>
	.description {
		margin: 8px 0 0;
		color: var(--color-text-muted);
	}

	.stats {
		margin-bottom: 14px;
	}

	.charts {
		grid-template-columns: repeat(auto-fit, minmax(240px, 1fr));
	}

	.log-form {
		align-items: flex-end;
		margin-bottom: 12px;
	}

	.links {
		list-style: none;
		padding: 0;
		margin: 0;
		display: flex;
		flex-direction: column;
		gap: 6px;
	}

	.links li {
		display: flex;
		justify-content: space-between;
		align-items: center;
		gap: 8px;
	}
</style>
