<script lang="ts">
	import { goto } from '$app/navigation';
	import { resolve } from '$app/paths';
	import { page } from '$app/state';
	import { auth } from '$lib/api/habitloop';
	import ErrorMessage from '$lib/components/ErrorMessage.svelte';
	import { community } from '$lib/state/community.svelte';
	import { session } from '$lib/state/session.svelte';
	import { hasErrors, validateLogin } from '$lib/validation';

	let email = $state('');
	let password = $state('');
	let touched = $state<Record<string, boolean>>({});
	let submitting = $state(false);
	let serverError = $state<unknown>(null);

	const errors = $derived(validateLogin({ email, password }));
	const expired = $derived(page.url.searchParams.get('expired') === '1');

	function nextPath(): string {
		const next = page.url.searchParams.get('next');
		return next && next.startsWith('/') && !next.startsWith('//') ? next : '/dashboard';
	}

	async function submit(event: SubmitEvent) {
		event.preventDefault();
		touched = { email: true, password: true };
		if (hasErrors(errors)) return;
		submitting = true;
		serverError = null;
		try {
			session.signIn(await auth.login({ email: email.trim(), password }));
			await community.load().catch(() => {});
			await goto(nextPath());
		} catch (error) {
			serverError = error;
		} finally {
			submitting = false;
		}
	}
</script>

<svelte:head><title>Log in · HabitLoop</title></svelte:head>

<div class="card auth">
	<div class="logo">
		<img src="/favicon.svg" alt="" width="40" height="40" />
		<span>HabitLoop</span>
	</div>
	<h1>Welcome back</h1>
	<p class="muted">Log in to track today's habits.</p>

	{#if expired}
		<p class="chip warn">Your session ended. Please log in again.</p>
	{/if}

	<form class="stack" onsubmit={submit} novalidate>
		<label class="field">
			<span>Email</span>
			<input
				type="email"
				autocomplete="email"
				bind:value={email}
				onblur={() => (touched.email = true)}
			/>
		</label>
		{#if touched.email && errors.email}<p class="error">{errors.email}</p>{/if}

		<label class="field">
			<span>Password</span>
			<input
				type="password"
				autocomplete="current-password"
				bind:value={password}
				onblur={() => (touched.password = true)}
			/>
		</label>
		{#if touched.password && errors.password}<p class="error">{errors.password}</p>{/if}

		<ErrorMessage error={serverError} />

		<button type="submit" disabled={submitting}>{submitting ? 'Logging in…' : 'Log in'}</button>
	</form>

	<p class="switch">New here? <a href={resolve('/register')}>Create an account</a></p>
</div>

<style>
	.auth {
		padding: 32px;
	}

	.logo {
		display: flex;
		align-items: center;
		gap: 10px;
		font-weight: 800;
		font-size: 1.4rem;
		color: var(--color-heading);
		margin-bottom: 20px;
	}

	form {
		margin-top: 20px;
	}

	.switch {
		margin: 20px 0 0;
		text-align: center;
	}
</style>
