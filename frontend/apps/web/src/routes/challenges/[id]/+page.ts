import { error, redirect } from '@sveltejs/kit';
import { ApiError } from '$lib/api/client';
import { analytics, challenges, communities } from '$lib/api/habitloop';
import { COMMUNITY_DEPENDENCY, community } from '$lib/state/community.svelte';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ params, depends, parent }) => {
	await parent();
	depends(COMMUNITY_DEPENDENCY, `hl:challenge:${params.id}`);
	const communityId = community.activeId;
	if (!communityId) redirect(307, '/challenges');

	let challenge;
	try {
		challenge = await challenges.get(communityId, params.id);
	} catch (e) {
		if (e instanceof ApiError && e.status === 404)
			error(404, 'This challenge is not in your active community (or it is private).');
		throw e;
	}

	const [leaderboard, members] = await Promise.allSettled([
		analytics.leaderboard(communityId, params.id),
		communities.members(communityId)
	]);
	return {
		communityId,
		challenge,
		leaderboard: leaderboard.status === 'fulfilled' ? leaderboard.value : null,
		members: members.status === 'fulfilled' ? members.value : []
	};
};
