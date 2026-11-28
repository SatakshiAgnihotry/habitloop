<script lang="ts">
	import { untrack } from 'svelte';
	import { resolve } from '$app/paths';
	import { integrations } from '$lib/api/habitloop';
	import ErrorMessage from '$lib/components/ErrorMessage.svelte';
	import HlPartnerTile from '$lib/components/stencil/HlPartnerTile.svelte';
	import { formatDateTime } from '$lib/dates';
	import { notices } from '$lib/state/notices.svelte';
	import { session } from '$lib/state/session.svelte';
	import type { Connection, Provider, RawEvent, SimulateRequest } from '$lib/types';
	import { hasErrors, validateSimulate } from '$lib/validation';

	const FAST_POLL_MS = 2_000; // while an event is still "Received" (on its way through the Lambda/router)
	const SLOW_POLL_MS = 10_000;

	let providers = $state<Provider[]>([]);
	let connections = $state<Connection[]>([]);
	let events = $state<RawEvent[]>([]);
	let loadError = $state<unknown>(null);
	let busy = $state(false);

	const pending = $derived(events.some((e) => e.status === 'Received'));

	async function loadAll() {
		try {
			const [p, c, e] = await Promise.all([
				integrations.providers(),
				integrations.mine(),
				integrations.events(20)
			]);
			providers = p;
			connections = c;
			events = e;
			loadError = null;
		} catch (error) {
			loadError = error;
		}
	}

	async function refreshEvents() {
		try {
			const [c, e] = await Promise.all([integrations.mine(), integrations.events(20)]);
			connections = c;
			events = e;
		} catch {
		}
	}

	$effect(() => {
		untrack(loadAll);
	});

	$effect(() => {
		const ms = pending ? FAST_POLL_MS : SLOW_POLL_MS;
		const timer = setInterval(() => {
			if (!document.hidden) void refreshEvents();
		}, ms);
		return () => clearInterval(timer);
	});

	function connectionFor(key: string) {
		return connections.find((c) => c.provider === key && c.status === 'Connected') ?? null;
	}

	async function connect(provider: string) {
		busy = true;
		try {
			await integrations.connect(provider);
			await loadAll();
			notices.success('Connected. Try "Simulate workout".');
		} catch (error) {
			notices.error(error);
		} finally {
			busy = false;
		}
	}

	async function disconnect(connectionId: string) {
		if (!confirm('Disconnect the Mock Wearable? Its new workouts will be rejected.')) return;
		busy = true;
		try {
			await integrations.disconnect(connectionId);
			await loadAll();
			notices.success('Disconnected.');
		} catch (error) {
			notices.error(error);
		} finally {
			busy = false;
		}
	}

	let activityType = $state('run');
	let distance = $state<number | null>(5);
	let distanceUnit = $state<'km' | 'mi'>('km');
	let durationMinutes = $state<number | null>(30);
	let steps = $state<number | null>(null);
	let simulateTouched = $state(false);
	const simulateErrors = $derived(validateSimulate({ distance, durationMinutes, steps }));

	async function simulate(connectionId: string) {
		simulateTouched = true;
		if (hasErrors(simulateErrors)) return;
		busy = true;
		try {
			const request: SimulateRequest = { activityType, distanceUnit };
			if (distance !== null) request.distance = distance;
			if (durationMinutes !== null) request.durationMinutes = durationMinutes;
			if (steps !== null) request.steps = steps;
			const raw = await integrations.simulate(connectionId, request);
			events = [raw, ...events.filter((e) => e.id !== raw.id)];
			notices.success(`Workout sent (${activityType}). Watch its status below.`);
		} catch (error) {
			notices.error(error);
		} finally {
			busy = false;
		}
	}
</script>

<svelte:head><title>Wearable · HabitLoop</title></svelte:head>

<div class="page-header">
	<div>
		<h1>Wearable</h1>
		<p>
			Workouts from a connected partner log your habits automatically: a run ticks a Running habit
			on the <a href={resolve('/dashboard')}>dashboard</a>.
		</p>
	</div>
</div>

<ErrorMessage error={loadError} />

<section class="grid partners">
	{#each providers as provider (provider.key)}
		{@const connection = connectionFor(provider.key)}
		<HlPartnerTile
			{provider}
			{connection}
			timezone={session.timezone}
			{busy}
			onconnect={connect}
			ondisconnect={disconnect}
		>
			{#if connection}
				<form
					class="simulate stack"
					aria-label="Simulate workout"
					onsubmit={(e) => {
						e.preventDefault();
						simulate(connection.id);
					}}
				>
					<strong>Simulate a workout</strong>
					<p class="muted small">
						Sends a signed partner webhook, exactly like a real band would. It goes through the
						event pipeline (Lambda normalizer) to the Activity Service.
					</p>
					<div class="row fields">
						<label class="field">
							<span>Activity</span>
							<select bind:value={activityType}>
								{#each provider.activityTypes as t (t)}
									<option value={t}>{t}</option>
								{/each}
								<option value="kayak">kayak (unsupported: gets rejected)</option>
							</select>
						</label>
						<label class="field">
							<span>Distance</span>
							<span class="row tight">
								<input
									type="number"
									min="0"
									max="1000"
									step="0.1"
									bind:value={distance}
									aria-label="Distance"
								/>
								<select bind:value={distanceUnit} aria-label="Distance unit">
									<option value="km">km</option>
									<option value="mi">mi</option>
								</select>
							</span>
						</label>
						<label class="field">
							<span>Minutes</span>
							<input type="number" min="0" max="1440" bind:value={durationMinutes} />
						</label>
						<label class="field">
							<span>Steps <span class="hint">(optional)</span></span>
							<input type="number" min="0" max="1000000" bind:value={steps} />
						</label>
					</div>
					{#if simulateTouched && hasErrors(simulateErrors)}
						<p class="error">{Object.values(simulateErrors)[0]}</p>
					{/if}
					<div>
						<button type="submit" disabled={busy}>⌚ Simulate workout</button>
					</div>
				</form>
			{/if}
		</HlPartnerTile>
	{/each}
</section>

<section class="card">
	<div class="row between">
		<h2>Recent events</h2>
		<span class="small muted" aria-live="polite">
			{pending ? 'Processing… checking every 2 s' : 'Checks every 10 s'}
		</span>
	</div>
	{#if events.length === 0}
		<p class="muted">No events yet. Connect the Mock Wearable and simulate a workout.</p>
	{:else}
		<div class="table-wrap">
			<table class="data" aria-label="Recent partner events">
				<thead>
					<tr>
						<th>Received</th><th>Activity</th><th>Status</th><th>Details</th><th>Event id</th>
					</tr>
				</thead>
				<tbody>
					{#each events as e (e.id)}
						<tr data-testid="raw-event">
							<td>{formatDateTime(e.receivedAt, session.timezone)}</td>
							<td>{e.activityType ?? '?'}</td>
							<td>
								<span
									class="chip"
									class:good={e.status === 'Processed'}
									class:bad={e.status === 'Rejected'}
									class:info={e.status === 'Received'}
								>
									{e.status}
								</span>
							</td>
							<td class="small">
								{#if e.rejectionReason}{e.rejectionReason}{:else if e.processedAt}Processed {formatDateTime(
										e.processedAt,
										session.timezone
									)}{/if}
							</td>
							<td class="small muted mono">{e.externalEventId}</td>
						</tr>
					{/each}
				</tbody>
			</table>
		</div>
		<p class="small muted">
			Received → the webhook stored it. Processed → normalized and handed to Activity (a matching
			habit is logged Done, unless it's below the habit's target). Rejected → see the reason.
		</p>
	{/if}
</section>

<style>
	.partners {
		grid-template-columns: minmax(0, 1fr);
		margin-bottom: 24px;
	}

	.fields {
		align-items: flex-start;
	}

	.fields .field {
		flex: 0 1 auto;
	}

	.fields input[type='number'] {
		width: 100px;
	}

	.tight {
		gap: 4px;
		flex-wrap: nowrap;
	}

	.simulate p {
		margin: 0;
	}

	.between {
		justify-content: space-between;
	}

	.mono {
		font-family: ui-monospace, 'Cascadia Code', Consolas, monospace;
	}
</style>
