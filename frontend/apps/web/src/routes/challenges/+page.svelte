<script lang="ts">
	import { goto, invalidate } from '$app/navigation';
	import { resolve } from '$app/paths';
	import { challenges, invites } from '$lib/api/habitloop';
	import ChallengeForm from '$lib/components/ChallengeForm.svelte';
	import HlChallengeCard from '$lib/components/stencil/HlChallengeCard.svelte';
	import { todayIn } from '$lib/dates';
	import { community } from '$lib/state/community.svelte';
	import { notices } from '$lib/state/notices.svelte';
	import { session } from '$lib/state/session.svelte';
	import type { Challenge, CreateChallengeRequest } from '$lib/types';

	let { data } = $props();

	let feed = $derived(data.feed);
	let showForm = $state(false);
	let busyId = $state<string | null>(null);
	let filter = $state<'all' | 'joined' | 'open'>('all');

	const today = $derived(todayIn(session.timezone));
	const reload = () => invalidate('hl:challenges');

	const shown = $derived(
		feed.filter((c) =>
			filter === 'joined' ? c.isParticipant : filter === 'open' ? !c.isParticipant : true
		)
	);

	function replace(updated: Challenge) {
		feed = feed.map((c) => (c.id === updated.id ? updated : c));
	}

	async function run(id: string, action: () => Promise<Challenge | null>, success: string) {
		busyId = id;
		try {
			const updated = await action();
			if (updated) replace(updated);
			notices.success(success);
			await reload();
		} catch (error) {
			notices.error(error);
		} finally {
			busyId = null;
		}
	}

	const join = (id: string) =>
		run(
			id,
			() => challenges.join(data.communityId!, id),
			'Joined! Link a habit so your Done days count.'
		);
	const accept = (inviteId: string) =>
		run(
			inviteId,
			() => invites.accept(data.communityId!, inviteId),
			'Invite accepted. You are in!'
		);
	const decline = (inviteId: string) =>
		run(
			inviteId,
			async () => {
				await invites.decline(data.communityId!, inviteId);
				return null;
			},
			'Invite declined.'
		);

	async function create(request: CreateChallengeRequest) {
		const created = await challenges.create(data.communityId!, request);
		notices.success(`Challenge "${created.name}" created. You joined it automatically.`);
		showForm = false;
		await goto(resolve('/challenges/[id]', { id: created.id }));
	}
</script>

<svelte:head><title>Challenges · HabitLoop</title></svelte:head>

{#if !data.communityId}
	<div class="card empty">
		<h3>Join a community first</h3>
		<p>Challenges live inside communities. Join a public one or use an invite code.</p>
		<a class="button" href={resolve('/communities')}>Find a community</a>
	</div>
{:else}
	<div class="page-header">
		<div>
			<h1>Challenges</h1>
			<p>
				In <strong>{community.active?.name}</strong>. Switch communities at the top to see others.
			</p>
		</div>
		<button onclick={() => (showForm = !showForm)}>{showForm ? 'Close' : '+ New challenge'}</button>
	</div>

	{#if showForm}
		<section>
			<ChallengeForm
				{today}
				defaultCategory={community.active?.category}
				onsubmit={create}
				oncancel={() => (showForm = false)}
			/>
		</section>
	{/if}

	{#if data.invites.length > 0}
		<section class="card invites" aria-label="Your invites">
			<h2>Invites for you</h2>
			<ul>
				{#each data.invites as invite (invite.id)}
					<li>
						<span>
							<strong>{invite.inviterDisplayName}</strong> invited you to
							<a href={resolve('/challenges/[id]', { id: invite.challengeId })}>
								{invite.challengeName}
							</a>
						</span>
						<span class="row">
							<button
								class="btn-small"
								disabled={busyId === invite.id}
								onclick={() => accept(invite.id)}
							>
								Accept
							</button>
							<button
								class="btn-small btn-secondary"
								disabled={busyId === invite.id}
								onclick={() => decline(invite.id)}
							>
								Decline
							</button>
						</span>
					</li>
				{/each}
			</ul>
		</section>
	{/if}

	<section>
		<div class="row filters" role="group" aria-label="Filter challenges">
			{#each [['all', 'All'], ['joined', 'Joined'], ['open', 'Not joined']] as [value, label] (value)}
				<button
					class="btn-small"
					class:btn-secondary={filter !== value}
					aria-pressed={filter === value}
					onclick={() => (filter = value as typeof filter)}
				>
					{label}
				</button>
			{/each}
		</div>

		{#if feed.length === 0}
			<div class="card empty">
				<h3>No challenges yet</h3>
				<p>Start one for your community.</p>
			</div>
		{:else if shown.length === 0}
			<p class="muted">Nothing here with this filter.</p>
		{:else}
			<div class="grid">
				{#each shown as challenge (challenge.id)}
					<HlChallengeCard
						{challenge}
						{today}
						busy={busyId === challenge.id || busyId === challenge.pendingInviteId}
						onselect={(id) => goto(resolve('/challenges/[id]', { id }))}
						onjoin={join}
						onaccept={accept}
						ondecline={decline}
					/>
				{/each}
			</div>
		{/if}
	</section>
{/if}

<style>
	.invites ul {
		list-style: none;
		padding: 0;
		margin: 0;
	}

	.invites li {
		display: flex;
		flex-wrap: wrap;
		align-items: center;
		justify-content: space-between;
		gap: 8px;
		padding: 8px 0;
		border-bottom: 1px solid var(--color-border);
	}

	.invites li:last-child {
		border-bottom: none;
	}

	.filters {
		margin-bottom: 14px;
	}
</style>
