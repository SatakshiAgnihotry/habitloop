<script lang="ts">
	import '@habitloop/ui/dist/components/hl-activity-summary';
	import type { Summary } from '$lib/types';

	let {
		summary,
		heading = 'Last 30 days'
	}: {
		summary: Summary['overall'] | null | undefined;
		heading?: string;
	} = $props();

	let el: HTMLHlActivitySummaryElement;

	$effect(() => {
		if (el) el.summary = summary ?? undefined;
	});
</script>

<hl-activity-summary bind:this={el} {heading}></hl-activity-summary>
