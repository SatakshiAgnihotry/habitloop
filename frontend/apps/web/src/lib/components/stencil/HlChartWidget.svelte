<script lang="ts">
	import '@habitloop/ui/dist/components/hl-chart-widget';
	import type { ChartPoint } from '@habitloop/ui';

	let {
		points,
		heading = '',
		type = 'bar',
		max,
		unit = '',
		height = 140,
		maxLabels = 8,
		valueLabel = 'Done',
		targetLabel = 'Planned',
		emptyText = 'No data yet'
	}: {
		points: ChartPoint[];
		heading?: string;
		type?: 'bar' | 'strip';
		max?: number;
		unit?: string;
		height?: number;
		maxLabels?: number;
		valueLabel?: string;
		targetLabel?: string;
		emptyText?: string;
	} = $props();

	let el: HTMLHlChartWidgetElement;

	$effect(() => {
		if (el) el.points = points;
	});
</script>

<hl-chart-widget
	bind:this={el}
	{heading}
	{type}
	{max}
	{unit}
	{height}
	max-labels={maxLabels}
	value-label={valueLabel}
	target-label={targetLabel}
	empty-text={emptyText}
></hl-chart-widget>
