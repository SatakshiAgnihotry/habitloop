<script lang="ts">
	import { notices } from '$lib/state/notices.svelte';
</script>

<div class="notices" aria-live="polite">
	{#each notices.items as notice (notice.id)}
		<div class="notice {notice.kind}" role={notice.kind === 'error' ? 'alert' : 'status'}>
			<span>{notice.text}</span>
			<button
				class="btn-ghost close"
				aria-label="Close message"
				onclick={() => notices.dismiss(notice.id)}
			>
				✕
			</button>
		</div>
	{/each}
</div>

<style>
	.notices {
		position: fixed;
		right: 16px;
		bottom: 16px;
		z-index: 200;
		display: flex;
		flex-direction: column;
		gap: 8px;
		max-width: min(420px, calc(100vw - 32px));
	}

	.notice {
		display: flex;
		align-items: flex-start;
		gap: 10px;
		padding: 12px 14px;
		border-radius: var(--radius-sm);
		background: var(--color-surface);
		border: 1px solid var(--color-border);
		border-left: 4px solid var(--color-primary);
		box-shadow: var(--shadow-md);
		font-size: 0.92rem;
	}

	.notice span {
		flex: 1;
	}

	.notice.success {
		border-left-color: var(--color-success);
	}

	.notice.error {
		border-left-color: var(--color-danger);
	}

	.close {
		padding: 0 4px;
	}
</style>
