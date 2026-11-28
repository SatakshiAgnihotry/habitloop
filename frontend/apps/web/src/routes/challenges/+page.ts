import { challenges, invites } from '$lib/api/habitloop';
import { COMMUNITY_DEPENDENCY, community } from '$lib/state/community.svelte';
import type { Challenge, Invite } from '$lib/types';
import type { PageLoad } from './$types';

export const load: PageLoad = async ({ depends, parent }) => {
	await parent();
	depends(COMMUNITY_DEPENDENCY, 'hl:challenges');
	const communityId = community.activeId;
	if (!communityId) return { communityId: null, feed: [] as Challenge[], invites: [] as Invite[] };

	const [feed, pending] = await Promise.all([
		challenges.feed(communityId),
		invites.mine(communityId)
	]);
	return { communityId, feed, invites: pending };
};
