import { error } from '@sveltejs/kit';
import { ApiError } from '$lib/api/client';
import { analytics, challenges, habits } from '$lib/api/habitloop';
import { COMMUNITY_DEPENDENCY, community } from '$lib/state/community.svelte';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ params, depends, parent }) => {
	await parent();
	depends(COMMUNITY_DEPENDENCY, `hl:habit:${params.id}`);

	let habit;
	try {
		habit = await habits.get(params.id);
	} catch (e) {
		if (e instanceof ApiError && e.status === 404) error(404, 'Habit not found.');
		throw e;
	}

	const communityId = community.activeId;
	const [stats, logs, feed] = await Promise.allSettled([
		analytics.habit(params.id),
		habits.logs(params.id),
		communityId ? challenges.feed(communityId) : Promise.resolve([])
	]);

	return {
		habit,
		stats: stats.status === 'fulfilled' ? stats.value : null,
		logs: logs.status === 'fulfilled' ? logs.value : [],
		challenges: feed.status === 'fulfilled' ? feed.value : []
	};
};
