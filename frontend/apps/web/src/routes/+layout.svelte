<script lang="ts">
	import '$lib/styles/global.css';
	import { goto } from '$app/navigation';
	import { resolve } from '$app/paths';
	import { navigating, page } from '$app/state';
	import CommunitySwitcher from '$lib/components/CommunitySwitcher.svelte';
	import Notices from '$lib/components/Notices.svelte';
	import { signOut } from '$lib/state';
	import { recommendations } from '$lib/state/recommendations.svelte';
	import { dashboard } from '$lib/state/dashboard.svelte';
	import { session } from '$lib/state/session.svelte';

	let { children } = $props();

	const links = [
		{ path: '/dashboard', label: 'Dashboard' },
		{ path: '/habits', label: 'Habits' },
		{ path: '/challenges', label: 'Challenges' },
		{ path: '/communities', label: 'Communities' },
		{ path: '/integrations', label: 'Wearable' },
		{ path: '/recommendations', label: 'Suggestions' }
	] as const;

	const isPublic = $derived(page.route.id === '/login' || page.route.id === '/register');
	const suggestionCount = $derived(
		Math.max(
			dashboard.suggestions.length,
			recommendations.loaded ? recommendations.items.length : 0
		)
	);

	function isActive(path: string): boolean {
		const id = page.route.id ?? '';
		return id === path || id.startsWith(`${path}/`);
	}

	async function logOut() {
		signOut();
		await goto(resolve('/login'));
	}
</script>

{#if navigating.to}
	<div class="nav-progress" role="status" aria-label="Loading page"></div>
{/if}

{#if session.isLoggedIn && !isPublic}
	<header>
		<div class="header-inner">
			<a class="brand" href={resolve('/dashboard')}>
				<img src="/favicon.svg" alt="" width="28" height="28" />
				HabitLoop
			</a>
			<nav aria-label="Main">
				{#each links as link (link.path)}
					<a href={resolve(link.path)} class:active={isActive(link.path)}>
						{link.label}
						{#if link.path === '/recommendations' && suggestionCount > 0}
							<span class="count" aria-label="{suggestionCount} new">{suggestionCount}</span>
						{/if}
					</a>
				{/each}
			</nav>
			<div class="tools">
				<CommunitySwitcher />
				<a
					class="user"
					href={resolve('/profile')}
					class:active={isActive('/profile')}
					title="Profile"
				>
					<span class="avatar" aria-hidden="true">{session.user?.displayName?.[0] ?? '?'}</span>
					<span class="name">{session.user?.displayName}</span>
				</a>
				<button class="btn-ghost" onclick={logOut}>Log out</button>
			</div>
		</div>
	</header>
{/if}

<main class:narrow={isPublic}>
	{@render children()}
</main>

<Notices />

<style>
	.nav-progress {
		position: fixed;
		top: 0;
		left: 0;
		right: 0;
		height: 3px;
		background: var(--color-primary);
		animation: nav-progress-sweep 1s ease-in-out infinite;
		z-index: 1000;
	}

	@keyframes nav-progress-sweep {
		0% {
			transform: translateX(-100%);
		}
		100% {
			transform: translateX(100%);
		}
	}

	header {
		background: var(--color-surface);
		box-shadow: var(--shadow-sm);
		position: sticky;
		top: 0;
		z-index: 100;
	}

	.header-inner {
		display: flex;
		flex-wrap: wrap;
		align-items: center;
		gap: 8px 16px;
		max-width: 1240px;
		margin: 0 auto;
		padding: 10px 20px;
	}

	.brand {
		display: flex;
		align-items: center;
		gap: 8px;
		font-weight: 800;
		font-size: 1.25rem;
		color: var(--color-heading);
	}

	.brand:hover {
		text-decoration: none;
	}

	nav {
		display: flex;
		flex-wrap: wrap;
		gap: 2px;
		flex: 1;
	}

	nav a,
	.user {
		color: var(--color-text-muted);
		font-weight: 500;
		font-size: 0.95rem;
		padding: 7px 10px;
		white-space: nowrap;
		border-radius: 999px;
		display: inline-flex;
		align-items: center;
		gap: 6px;
	}

	nav a:hover,
	.user:hover {
		color: var(--color-heading);
		text-decoration: none;
	}

	nav a.active,
	.user.active {
		background: var(--color-primary-light);
		color: var(--color-primary-dark);
	}

	.count {
		background: var(--color-accent);
		color: #fff;
		font-size: 0.7rem;
		font-weight: 700;
		border-radius: 999px;
		padding: 0 6px;
		line-height: 1.4;
	}

	.tools {
		display: flex;
		align-items: center;
		gap: 8px;
	}

	.avatar {
		display: inline-grid;
		place-items: center;
		width: 26px;
		height: 26px;
		border-radius: 50%;
		background: var(--color-primary);
		color: #fff;
		font-weight: 700;
		font-size: 0.8rem;
		text-transform: uppercase;
	}

	main.narrow {
		max-width: 460px;
		padding-top: 56px;
	}

	@media (max-width: 1180px) {
		nav {
			order: 3;
			flex-basis: 100%;
			overflow-x: auto;
			flex-wrap: nowrap;
		}

		.name {
			display: none;
		}
	}
</style>
