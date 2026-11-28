<script lang="ts">
	import { goto } from '$app/navigation';
	import { resolve } from '$app/paths';
	import {
		communities as communitiesApi,
		habits as habitsApi,
		integrations
	} from '$lib/api/habitloop';
	import CommunityForms from '$lib/components/CommunityForms.svelte';
	import ErrorMessage from '$lib/components/ErrorMessage.svelte';
	import HabitForm from '$lib/components/HabitForm.svelte';
	import HlPartnerTile from '$lib/components/stencil/HlPartnerTile.svelte';
	import { todayIn } from '$lib/dates';
	import { community } from '$lib/state/community.svelte';
	import { habits } from '$lib/state/habits.svelte';
	import { notices } from '$lib/state/notices.svelte';
	import { session } from '$lib/state/session.svelte';
	import type { Community, Connection, CreateHabitRequest, Provider } from '$lib/types';

	const steps = ['Community', 'First habit', 'Wearable'] as const;
	let step = $state(0);

	let discover = $state<Community[]>([]);
	let providers = $state<Provider[]>([]);
	let connections = $state<Connection[]>([]);
	let loadError = $state<unknown>(null);
	let busy = $state(false);
	let lastCreated = $state<Community | null>(null);

	const today = $derived(todayIn(session.timezone));

	$effect(() => {
		void (async () => {
			try {
				const [found, , list, mine] = await Promise.all([
					communitiesApi.discover(),
					habits.load(),
					integrations.providers(),
					integrations.mine()
				]);
				discover = found;
				providers = list;
				connections = mine;
			} catch (error) {
				loadError = error;
			}
		})();
	});

	async function joined(c: Community, how: 'joined' | 'created') {
		await community.add(c);
		await community.setActive(c.id);
		discover = discover.filter((d) => d.id !== c.id);
		if (how === 'created' && c.inviteCode) lastCreated = c;
		notices.success(how === 'created' ? `Created ${c.name}.` : `You joined ${c.name}.`);
		if (!lastCreated) step = 1;
	}

	async function joinPublic(c: Community) {
		busy = true;
		try {
			await joined(await communitiesApi.join(c.id), 'joined');
		} catch (error) {
			notices.error(error);
		} finally {
			busy = false;
		}
	}

	async function createHabit(request: CreateHabitRequest) {
		const habit = await habitsApi.create(request);
		habits.upsert(habit);
		notices.success(`Habit "${habit.name}" created.`);
		step = 2;
	}

	async function connect(provider: string) {
		busy = true;
		try {
			const connection = await integrations.connect(provider);
			connections = [...connections.filter((c) => c.provider !== provider), connection];
			notices.success('Mock Wearable connected.');
		} catch (error) {
			notices.error(error);
		} finally {
			busy = false;
		}
	}
</script>

<svelte:head><title>Get started · HabitLoop</title></svelte:head>

<div class="page-header">
	<div>
		<h1>Welcome, {session.user?.displayName}!</h1>
		<p>Three quick steps and you're ready.</p>
	</div>
	<a class="button btn-secondary" href={resolve('/dashboard')}>Skip to dashboard</a>
</div>

<ol class="steps" aria-label="Onboarding steps">
	{#each steps as label, i (label)}
		<li
			class:current={i === step}
			class:done={i < step}
			aria-current={i === step ? 'step' : undefined}
		>
			<button class="btn-ghost" onclick={() => (step = i)}>
				<span class="num">{i < step ? '✓' : i + 1}</span>{label}
			</button>
		</li>
	{/each}
</ol>

<ErrorMessage error={loadError} />

{#if step === 0}
	<section class="stack" aria-label="Step 1: community">
		<h2>Step 1 · Join or create a community</h2>
		<p class="muted">
			Communities hold challenges. Your habits stay private; only challenge progress is shared.
		</p>

		{#if community.list.length > 0}
			<div class="card">
				<p>
					You're in: <strong>{community.list.map((c) => c.name).join(', ')}</strong>
				</p>
				{#if lastCreated?.inviteCode}
					<p>
						Invite code for <strong>{lastCreated.name}</strong>:
						<code class="invite-code">{lastCreated.inviteCode}</code>. Share it with friends so they
						can join.
					</p>
				{/if}
				<button onclick={() => (step = 1)}>Next: first habit</button>
			</div>
		{/if}

		{#if discover.length > 0}
			<h3>Public communities</h3>
			<div class="grid">
				{#each discover as c (c.id)}
					<div class="card community">
						<div>
							<strong>{c.name}</strong>
							{#if c.category}<span class="chip">{c.category}</span>{/if}
						</div>
						{#if c.description}<p class="muted small">{c.description}</p>{/if}
						<div class="row">
							<span class="muted small">
								{c.memberCount}
								{c.memberCount === 1 ? 'member' : 'members'}
							</span>
							<button class="btn-small" disabled={busy} onclick={() => joinPublic(c)}>Join</button>
						</div>
					</div>
				{/each}
			</div>
		{/if}

		<CommunityForms ondone={joined} />
	</section>
{:else if step === 1}
	<section class="stack" aria-label="Step 2: first habit">
		<h2>Step 2 · Create your first habit</h2>
		{#if habits.active.length > 0}
			<div class="card">
				<p>You already have: <strong>{habits.active.map((h) => h.name).join(', ')}</strong></p>
				<button onclick={() => (step = 2)}>Next: wearable</button>
			</div>
		{/if}
		<div class="card">
			<HabitForm {today} onsubmit={createHabit} submitLabel="Create habit" />
		</div>
	</section>
{:else}
	<section class="stack" aria-label="Step 3: wearable">
		<h2>Step 3 · Connect a wearable <span class="muted small">(optional)</span></h2>
		<p class="muted">
			The Mock Wearable is a pretend fitness band. Its workouts log matching habits automatically.
		</p>
		<div class="grid">
			{#each providers as provider (provider.key)}
				<HlPartnerTile
					{provider}
					connection={connections.find(
						(c) => c.provider === provider.key && c.status === 'Connected'
					)}
					timezone={session.timezone}
					{busy}
					onconnect={connect}
				/>
			{/each}
		</div>
		<div class="row">
			<button onclick={() => goto(resolve('/dashboard'))}>Finish: go to my dashboard</button>
		</div>
	</section>
{/if}

<style>
	.steps {
		display: flex;
		flex-wrap: wrap;
		gap: 8px;
		list-style: none;
		padding: 0;
		margin: 0 0 24px;
	}

	.steps button {
		gap: 8px;
		border-radius: 999px;
	}

	.steps .current button {
		background: var(--color-primary-light);
		color: var(--color-primary-dark);
	}

	.num {
		display: inline-grid;
		place-items: center;
		width: 22px;
		height: 22px;
		border-radius: 50%;
		background: var(--color-surface-alt);
		font-size: 0.8rem;
	}

	.current .num {
		background: var(--color-primary);
		color: #fff;
	}

	.done .num {
		background: var(--color-success);
		color: #fff;
	}

	.community {
		display: flex;
		flex-direction: column;
		gap: 8px;
		padding: 16px;
	}

	.community .row {
		justify-content: space-between;
	}

	.community p {
		margin: 0;
	}

	.invite-code {
		font-size: 1.1rem;
		letter-spacing: 0.1em;
		background: var(--color-surface-alt);
		padding: 2px 8px;
		border-radius: 6px;
	}
</style>
