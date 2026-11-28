import { redirect } from '@sveltejs/kit';
import { users } from '$lib/api/habitloop';
import { community } from '$lib/state/community.svelte';
import { session } from '$lib/state/session.svelte';
import type { LayoutLoad } from './$types';

export const ssr = false;
export const prerender = false;

const PUBLIC_ROUTES = new Set(['/login', '/register']);
let profileRefreshed = false;

export const load: LayoutLoad = async ({ url, route }) => {
	const isPublic = PUBLIC_ROUTES.has(route.id ?? '');

	if (!session.isLoggedIn) {
		profileRefreshed = false;
		if (!isPublic) redirect(307, `/login?next=${encodeURIComponent(url.pathname + url.search)}`);
		return {};
	}
	if (isPublic) redirect(307, '/dashboard');

	const work: Promise<unknown>[] = [];
	if (!profileRefreshed) {
		profileRefreshed = true;
		work.push(users.me().then((user) => session.setUser(user)));
	}
	if (!community.loaded) work.push(community.load());
	await Promise.allSettled(work);
	return {};
};
