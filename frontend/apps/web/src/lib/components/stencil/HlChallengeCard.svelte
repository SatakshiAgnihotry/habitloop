<script lang="ts">
	import '@habitloop/ui/dist/components/hl-challenge-card';
	import type { Snippet } from 'svelte';
	import type { Challenge } from '$lib/types';
	import { listen } from './listen';

	let {
		challenge,
		today,
		busy = false,
		onselect,
		onjoin,
		onaccept,
		ondecline,
		children
	}: {
		challenge: Challenge;
		today?: string;
		busy?: boolean;
		onselect?: (challengeId: string) => void;
		onjoin?: (challengeId: string) => void;
		onaccept?: (inviteId: string) => void;
		ondecline?: (inviteId: string) => void;
		children?: Snippet;
	} = $props();

	let el: HTMLHlChallengeCardElement;

	$effect(() => {
		if (el) el.challenge = challenge;
	});
	$effect(() => listen(el, 'challengeselect', onselect));
	$effect(() => listen(el, 'challengejoin', onjoin));
	$effect(() => listen(el, 'inviteaccept', onaccept));
	$effect(() => listen(el, 'invitedecline', ondecline));
</script>

<hl-challenge-card bind:this={el} {today} {busy}>
	{@render children?.()}
</hl-challenge-card>
