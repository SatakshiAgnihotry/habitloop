<script lang="ts">
	import '@habitloop/ui/dist/components/hl-recommendation-card';
	import type { Recommendation } from '$lib/types';
	import { listen } from './listen';

	let {
		recommendation,
		busy = false,
		onaccept,
		ondismiss
	}: {
		recommendation: Recommendation;
		busy?: boolean;
		onaccept?: (id: string) => void;
		ondismiss?: (id: string) => void;
	} = $props();

	let el: HTMLHlRecommendationCardElement;

	$effect(() => {
		if (el) el.recommendation = recommendation;
	});
	$effect(() => listen(el, 'recommendationaccept', onaccept));
	$effect(() => listen(el, 'recommendationdismiss', ondismiss));
</script>

<hl-recommendation-card bind:this={el} {busy}></hl-recommendation-card>
