<script lang="ts">
	import { goto } from '$app/navigation';
	import { resolve } from '$app/paths';
	import { auth } from '$lib/api/habitloop';
	import ErrorMessage from '$lib/components/ErrorMessage.svelte';
	import { browserTimezone } from '$lib/dates';
	import { community } from '$lib/state/community.svelte';
	import { session } from '$lib/state/session.svelte';
	import { hasErrors, validateRegister } from '$lib/validation';

	let displayName = $state('');
	let email = $state('');
	let password = $state('');
	const timezone = browserTimezone();

	let touched = $state<Record<string, boolean>>({});
	let submitting = $state(false);
	let serverError = $state<unknown>(null);

	const errors = $derived(validateRegister({ email, password, displayName }));

	async function submit(event: SubmitEvent) {
		event.preventDefault();
		touched = { displayName: true, email: true, password: true };
		if (hasErrors(errors)) return;
		submitting = true;
		serverError = null;
		try {
			session.signIn(
				await auth.register({
					email: email.trim(),
					password,
					displayName: displayName.trim(),
					timezone
				})
			);
			await community.load().catch(() => {});
			await goto(resolve('/onboarding'));
		} catch (error) {
			serverError = error;
		} finally {
			submitting = false;
		}
	}
</script>

<svelte:head><title>Create account · HabitLoop</title></svelte:head>

<div class="card auth">
	<div class="logo">
		<img src="/favicon.svg" alt="" width="40" height="40" />
		<span>HabitLoop</span>
	</div>
	<h1>Create your account</h1>
	<p class="muted">Build habits, join challenges with your community, and connect a wearable.</p>

	<form class="stack" onsubmit={submit} novalidate>
		<label class="field">
			<span>Your name</span>
			<input
				type="text"
				autocomplete="name"
				bind:value={displayName}
				onblur={() => (touched.displayName = true)}
			/>
		</label>
		{#if touched.displayName && errors.displayName}<p class="error">{errors.displayName}</p>{/if}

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
				autocomplete="new-password"
				bind:value={password}
				onblur={() => (touched.password = true)}
			/>
			<span class="hint">8–100 characters, at least one letter and one digit.</span>
		</label>
		{#if touched.password && errors.password}<p class="error">{errors.password}</p>{/if}

		<p class="small muted">Timezone: <strong>{timezone}</strong> (from your browser)</p>

		<ErrorMessage error={serverError} />

		<button type="submit" disabled={submitting}>
			{submitting ? 'Creating account…' : 'Create account'}
		</button>
	</form>

	<p class="switch">Already have an account? <a href={resolve('/login')}>Log in</a></p>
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
