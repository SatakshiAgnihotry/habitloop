<script lang="ts">
	import '@habitloop/ui/dist/components/hl-partner-tile';
	import type { Snippet } from 'svelte';
	import type { Connection, Provider } from '$lib/types';
	import { listen } from './listen';

	let {
		provider,
		connection,
		timezone,
		busy = false,
		onconnect,
		ondisconnect,
		children
	}: {
		provider: Provider;
		connection?: Connection | null;
		timezone?: string;
		busy?: boolean;
		onconnect?: (providerKey: string) => void;
		ondisconnect?: (connectionId: string) => void;
		children?: Snippet;
	} = $props();

	let el: HTMLHlPartnerTileElement;

	$effect(() => {
		if (el) el.provider = provider;
	});
	$effect(() => {
		if (el) el.connection = connection ?? null;
	});
	$effect(() => listen(el, 'partnerconnect', onconnect));
	$effect(() => listen(el, 'partnerdisconnect', ondisconnect));
</script>

<hl-partner-tile bind:this={el} {timezone} {busy}>
	{@render children?.()}
</hl-partner-tile>
