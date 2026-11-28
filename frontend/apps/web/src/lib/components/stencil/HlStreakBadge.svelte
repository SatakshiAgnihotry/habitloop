<script lang="ts">
	import '@habitloop/ui/dist/components/hl-streak-badge';

	let {
		current = 0,
		longest,
		unit = 'days',
		showLongest = false
	}: {
		current?: number;
		longest?: number;
		unit?: 'days' | 'weeks';
		showLongest?: boolean;
	} = $props();
</script>

<hl-streak-badge {current} {longest} {unit} show-longest={showLongest}></hl-streak-badge>
