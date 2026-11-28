<script lang="ts">
	import { invalidate } from '$app/navigation';
	import { resolve } from '$app/paths';
	import { challengePhase } from '@habitloop/ui';
	import { challenges, habits as habitsApi, invites } from '$lib/api/habitloop';
	import { formatDayRange, todayIn } from '$lib/dates';
	import { habits } from '$lib/state/habits.svelte';
	import { notices } from '$lib/state/notices.svelte';
	import { session } from '$lib/state/session.svelte';

	let { data } = $props();

	let challenge = $derived(data.challenge);
	let busy = $state(false);
	let habitChoice = $state('');
	let inviteeId = $state('');

	const today = $derived(todayIn(session.timezone));
	const phase = $derived(challengePhase(challenge.startDate, challenge.endDate, today));
	const reload = () => invalidate(`hl:challenge:${challenge.id}`);

	$effect(() => {
		if (!habits.loaded) habits.load().catch(() => {});
	});

	const linkedHabits = $derived(
		habits.active.filter((h) => h.linkedChallenges.some((l) => l.challengeId === challenge.id))
	);
	const linkableHabits = $derived(
		habits.active.filter((h) => !h.linkedChallenges.some((l) => l.challengeId === challenge.id))
	);
	const invitable = $derived(data.members.filter((m) => m.userId !== session.user?.id));

	async function act(action: () => Promise<unknown>, success: string) {
		busy = true;
		try {
			await action();
			notices.success(success);
			await reload();
		} catch (error) {
			notices.error(error);
		} finally {
			busy = false;
		}
	}

	const join = () =>
		act(async () => {
			challenge = await challenges.join(data.communityId, challenge.id);
		}, 'Joined! Now link a habit below.');
	const acceptInvite = () =>
		act(async () => {
			challenge = await invites.accept(data.communityId, challenge.pendingInviteId!);
		}, 'Invite accepted. You are in!');
	const declineInvite = () =>
		act(() => invites.decline(data.communityId, challenge.pendingInviteId!), 'Invite declined.');

	const linkHabit = () =>
		act(async () => {
			habits.upsert(await habitsApi.linkChallenge(habitChoice, challenge.id));
			habitChoice = '';
		}, 'Habit linked. Its Done days now count here.');

	const sendInvite = () =>
		act(async () => {
			await challenges.invite(data.communityId, challenge.id, inviteeId);
			inviteeId = '';
		}, 'Invite sent.');
</script>

<svelte:head><title>{challenge.name} · HabitLoop</title></svelte:head>

<div class="page-header">
	<div>
		<p class="small"><a href={resolve('/challenges')}>← All challenges</a></p>
		<h1>{challenge.name}</h1>
		<div class="row">
			<span class="chip">{challenge.category}</span>
			<span class="chip" class:good={phase === 'active'} class:info={phase === 'upcoming'}>
				{phase === 'active' ? 'Active' : phase === 'upcoming' ? 'Upcoming' : 'Ended'}
			</span>
			<span class="chip">{challenge.visibility === 'Private' ? '🔒 Private' : 'Public'}</span>
			<span class="muted">
				{formatDayRange(challenge.startDate, challenge.endDate)} · goal {challenge.targetDays} days ·
				{challenge.participantCount}
				{challenge.participantCount === 1 ? 'person' : 'people'}
			</span>
		</div>
		{#if challenge.description}<p class="description">{challenge.description}</p>{/if}
	</div>
	<div class="row">
		{#if challenge.isParticipant}
			<span class="chip good joined">✓ You joined</span>
		{:else if challenge.pendingInviteId}
			<button disabled={busy} onclick={acceptInvite}>Accept invite</button>
			<button class="btn-secondary" disabled={busy} onclick={declineInvite}>Decline</button>
		{:else if challenge.visibility === 'Public' && phase !== 'ended'}
			<button disabled={busy} onclick={join}>Join challenge</button>
		{/if}
	</div>
</div>

<section class="two-col">
	<div class="card">
		<h2>Leaderboard</h2>
		{#if !data.leaderboard}
			<p class="muted">The leaderboard isn't available right now.</p>
		{:else if data.leaderboard.entries.length === 0}
			<p class="muted">No one has joined yet.</p>
		{:else}
			<div class="table-wrap">
				<table class="data leaderboard">
					<thead><tr><th>#</th><th>Name</th><th>Days done</th><th>Progress</th></tr></thead>
					<tbody>
						{#each data.leaderboard.entries as entry (entry.userId)}
							<tr class:me={entry.isMe}>
								<td>
									{entry.rank === 1
										? '🥇'
										: entry.rank === 2
											? '🥈'
											: entry.rank === 3
												? '🥉'
												: entry.rank}
								</td>
								<td>{entry.displayName}{entry.isMe ? ' (you)' : ''}</td>
								<td>{entry.daysCompleted} / {data.leaderboard.targetDays}</td>
								<td class="progress-cell">
									<div class="bar" aria-hidden="true">
										<div class="fill" style:width="{Math.min(100, entry.progressPct)}%"></div>
									</div>
									<span>{entry.progressPct.toFixed(0)}%</span>
								</td>
							</tr>
						{/each}
					</tbody>
				</table>
			</div>
			<p class="small muted">
				A day counts when a habit linked to this challenge is Done, within the challenge dates.
			</p>
		{/if}
	</div>

	<aside class="stack">
		{#if challenge.isParticipant}
			<div class="card stack">
				<h2>Your habits here</h2>
				{#if linkedHabits.length === 0}
					<p class="muted small">Link a habit so its Done days count on the leaderboard.</p>
				{:else}
					<ul class="plain">
						{#each linkedHabits as h (h.id)}
							<li><a href={resolve('/habits/[id]', { id: h.id })}>{h.name}</a></li>
						{/each}
					</ul>
				{/if}
				{#if linkableHabits.length > 0}
					<div class="row">
						<select bind:value={habitChoice} aria-label="Habit to link">
							<option value="">Pick a habit…</option>
							{#each linkableHabits as h (h.id)}
								<option value={h.id}>{h.name} ({h.category})</option>
							{/each}
						</select>
						<button class="btn-small" disabled={!habitChoice || busy} onclick={linkHabit}>
							Link
						</button>
					</div>
				{:else if habits.loaded && habits.active.length === 0}
					<a href={resolve('/habits/new')}>Create a habit first</a>
				{/if}
			</div>

			<div class="card stack">
				<h2>Invite someone</h2>
				<p class="muted small">
					Invite another member of this community. Private challenges are invite-only.
				</p>
				{#if invitable.length === 0}
					<p class="muted small">No other members yet.</p>
				{:else}
					<div class="row">
						<select bind:value={inviteeId} aria-label="Member to invite">
							<option value="">Pick a member…</option>
							{#each invitable as m (m.userId)}
								<option value={m.userId}>{m.displayName}</option>
							{/each}
						</select>
						<button class="btn-small" disabled={!inviteeId || busy} onclick={sendInvite}>
							Invite
						</button>
					</div>
				{/if}
			</div>
		{:else}
			<div class="card">
				<p class="muted">Join this challenge to link your habits and appear on the leaderboard.</p>
			</div>
		{/if}
	</aside>
</section>

<style>
	.description {
		margin: 8px 0 0;
		color: var(--color-text-muted);
	}

	.progress-cell {
		display: flex;
		align-items: center;
		gap: 8px;
		min-width: 140px;
	}

	.bar {
		flex: 1;
		height: 8px;
		border-radius: 999px;
		background: var(--color-surface-alt);
		overflow: hidden;
	}

	.fill {
		height: 100%;
		background: var(--color-success);
	}

	.plain {
		margin: 0;
		padding-left: 18px;
	}
</style>
