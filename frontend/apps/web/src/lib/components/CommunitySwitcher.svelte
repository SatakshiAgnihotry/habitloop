<script lang="ts">
	import { resolve } from '$app/paths';
	import { community } from '$lib/state/community.svelte';

	async function change(event: Event & { currentTarget: HTMLSelectElement }) {
		await community.setActive(event.currentTarget.value || null);
	}
</script>

{#if community.list.length > 0}
	<label class="switcher" title="Active community: its challenges and leaderboards are shown">
		<span class="sr-only">Community</span>
		<select value={community.activeId ?? ''} onchange={change} aria-label="Active community">
			{#each community.list as c (c.id)}
				<option value={c.id}>{c.visibility === 'Private' ? '🔒 ' : ''}{c.name}</option>
			{/each}
		</select>
	</label>
{:else if community.loaded}
	<a class="join-link" href={resolve('/communities')}>Join a community</a>
{/if}

<style>
	.switcher {
		display: flex;
		align-items: center;
		gap: 8px;
	}

	select {
		padding: 6px 10px;
		max-width: 180px;
		font-weight: 600;
	}

	.join-link {
		font-weight: 600;
		font-size: 0.9rem;
	}
</style>
