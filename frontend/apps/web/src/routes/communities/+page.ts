import { analytics, communities } from '$lib/api/habitloop';
import { COMMUNITY_DEPENDENCY, community } from '$lib/state/community.svelte';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ depends, parent }) => {
	await parent();
	depends(COMMUNITY_DEPENDENCY, 'hl:communities');
	const activeId = community.activeId;
	const [discover, cohorts] = await Promise.allSettled([
		communities.discover(),
		activeId ? analytics.cohorts(activeId, 6) : Promise.resolve(null)
	]);
	return {
		discover: discover.status === 'fulfilled' ? discover.value : [],
		discoverError: discover.status === 'rejected' ? discover.reason : null,
		cohorts: cohorts.status === 'fulfilled' ? cohorts.value : null
	};
};
