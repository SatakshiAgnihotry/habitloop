<script lang="ts">
	import { ApiError } from '$lib/api/client';

	let { error }: { error: unknown } = $props();

	const message = $derived(error instanceof Error ? error.message : error ? String(error) : '');
	const details = $derived(error instanceof ApiError ? error.errors : []);
</script>

{#if message}
	<div class="error-box" role="alert">
		<strong>{message}</strong>
		{#if details.length}
			<ul>
				{#each details as detail (detail)}
					<li>{detail}</li>
				{/each}
			</ul>
		{/if}
	</div>
{/if}

<style>
	.error-box {
		background: var(--color-danger-light);
		color: var(--color-danger);
		border-radius: var(--radius-sm);
		padding: 10px 14px;
		font-size: 0.92rem;
	}

	ul {
		margin: 6px 0 0;
		padding-left: 18px;
	}
</style>
