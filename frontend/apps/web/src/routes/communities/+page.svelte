<script lang="ts">
	import { invalidate } from '$app/navigation';
	import type { ChartPoint } from '@habitloop/ui';
	import { communities } from '$lib/api/habitloop';
	import CommunityForms from '$lib/components/CommunityForms.svelte';
	import ErrorMessage from '$lib/components/ErrorMessage.svelte';
	import HlChartWidget from '$lib/components/stencil/HlChartWidget.svelte';
	import { formatDay } from '$lib/dates';
	import { community } from '$lib/state/community.svelte';
	import { notices } from '$lib/state/notices.svelte';
	import { ACTIVITY_CATEGORIES } from '$lib/types';
	import type { Community } from '$lib/types';

	let { data } = $props();

	let discover = $derived(data.discover);
	let category = $state('');
	let busyId = $state<string | null>(null);

	const shownDiscover = $derived(
		category ? discover.filter((c) => c.category === category) : discover
	);

	async function joined(c: Community, how: 'joined' | 'created') {
		await community.add(c);
		await community.setActive(c.id);
		discover = discover.filter((d) => d.id !== c.id);
		notices.success(
			how === 'created'
				? c.inviteCode
					? `Created ${c.name}. Invite code: ${c.inviteCode}`
					: `Created ${c.name}.`
				: `You joined ${c.name}.`
		);
		await invalidate('hl:communities');
	}

	async function joinPublic(c: Community) {
		busyId = c.id;
		try {
			await joined(await communities.join(c.id), 'joined');
		} catch (error) {
			notices.error(error);
		} finally {
			busyId = null;
		}
	}

	async function copy(code: string) {
		try {
			await navigator.clipboard.writeText(code);
			notices.success('Invite code copied.');
		} catch {
			notices.push('info', `Invite code: ${code}`);
		}
	}

	const weeks: ChartPoint[] = $derived(
		(data.cohorts?.weeks ?? []).map((w) => ({
			label: formatDay(w.weekStart),
			value: w.totalDone,
			title: `Week of ${formatDay(w.weekStart)}: ${w.totalDone} done by ${w.activeMembers} active members (${w.avgDonePerActiveMember.toFixed(1)} each)`
		}))
	);
	const byCategory: ChartPoint[] = $derived(
		(data.cohorts?.byCategory ?? []).map((c) => ({ label: c.category, value: c.totalDone }))
	);
</script>

<svelte:head><title>Communities · HabitLoop</title></svelte:head>

<div class="page-header">
	<div>
		<h1>Communities</h1>
		<p>Each community has its own challenges and leaderboard. Pick the active one at the top.</p>
	</div>
</div>

<section aria-label="Your communities">
	<h2>Yours</h2>
	{#if community.list.length === 0}
		<p class="muted">
			You're not in a community yet. Join a public one below or use an invite code.
		</p>
	{:else}
		<div class="grid">
			{#each community.list as c (c.id)}
				<div class="card community" class:active={c.id === community.activeId}>
					<div class="row between">
						<strong class="name">{c.name}</strong>
						<span class="chip">{c.visibility === 'Private' ? '🔒 Private' : 'Public'}</span>
					</div>
					{#if c.description}<p class="muted small">{c.description}</p>{/if}
					<div class="row small">
						{#if c.category}<span class="chip">{c.category}</span>{/if}
						<span class="muted">
							{c.memberCount}
							{c.memberCount === 1 ? 'member' : 'members'} · you are {c.myRole?.toLowerCase()}
						</span>
					</div>
					{#if c.inviteCode}
						<div class="row small">
							<span class="muted">Invite code</span>
							<code class="invite-code">{c.inviteCode}</code>
							<button class="btn-ghost btn-small" onclick={() => copy(c.inviteCode!)}>Copy</button>
						</div>
					{/if}
					{#if c.id === community.activeId}
						<span class="chip good">Active</span>
					{:else}
						<button class="btn-small btn-secondary" onclick={() => community.setActive(c.id)}>
							Make active
						</button>
					{/if}
				</div>
			{/each}
		</div>
	{/if}
</section>

{#if community.active}
	<section class="card" aria-label="Group trends">
		<h2>Group trends · {community.active.name}</h2>
		<p class="muted small">
			Done logs of habits linked to this community's challenges, per week (Monday start).
		</p>
		{#if data.cohorts && data.cohorts.weeks.length > 0}
			<div class="grid trends">
				<HlChartWidget heading="Done per week" points={weeks} valueLabel="Done" />
				<HlChartWidget heading="By category" points={byCategory} />
			</div>
			<div class="table-wrap">
				<table class="data">
					<thead>
						<tr><th>Week of</th><th>Active members</th><th>Done</th><th>Per member</th></tr>
					</thead>
					<tbody>
						{#each data.cohorts.weeks as w (w.weekStart)}
							<tr>
								<td>{formatDay(w.weekStart, true)}</td>
								<td>{w.activeMembers}</td>
								<td>{w.totalDone}</td>
								<td>{w.avgDonePerActiveMember.toFixed(1)}</td>
							</tr>
						{/each}
					</tbody>
				</table>
			</div>
		{:else}
			<p class="muted">No activity yet. Join a challenge and link a habit to get things going.</p>
		{/if}
	</section>
{/if}

<section aria-label="Discover">
	<div class="row between">
		<h2>Discover public communities</h2>
		<select bind:value={category} aria-label="Filter by category">
			<option value="">All categories</option>
			{#each ACTIVITY_CATEGORIES as c (c)}
				<option value={c}>{c}</option>
			{/each}
		</select>
	</div>
	<ErrorMessage error={data.discoverError} />
	{#if shownDiscover.length === 0}
		<p class="muted">No public communities to join{category ? ` in ${category}` : ''}.</p>
	{:else}
		<div class="grid">
			{#each shownDiscover as c (c.id)}
				<div class="card community">
					<div class="row between">
						<strong class="name">{c.name}</strong>
						{#if c.category}<span class="chip">{c.category}</span>{/if}
					</div>
					{#if c.description}<p class="muted small">{c.description}</p>{/if}
					<div class="row between">
						<span class="muted small">
							{c.memberCount}
							{c.memberCount === 1 ? 'member' : 'members'}
						</span>
						<button class="btn-small" disabled={busyId === c.id} onclick={() => joinPublic(c)}>
							Join
						</button>
					</div>
				</div>
			{/each}
		</div>
	{/if}
</section>

<section aria-label="Join or create">
	<h2>Join by code or create your own</h2>
	<CommunityForms ondone={joined} />
</section>

<style>
	.community {
		display: flex;
		flex-direction: column;
		gap: 8px;
		align-items: flex-start;
	}

	.community.active {
		border-color: var(--color-primary);
	}

	.community p {
		margin: 0;
	}

	.community .row {
		width: 100%;
	}

	.between {
		justify-content: space-between;
	}

	.name {
		color: var(--color-heading);
	}

	.invite-code {
		letter-spacing: 0.1em;
		background: var(--color-surface-alt);
		padding: 1px 8px;
		border-radius: 6px;
		font-weight: 700;
	}

	.trends {
		grid-template-columns: repeat(auto-fit, minmax(260px, 1fr));
		margin-bottom: 16px;
	}
</style>
