import { goto } from '$app/navigation';
import { resolve } from '$app/paths';
import { configureApi } from '$lib/api/client';
import { signOut } from '$lib/state';
import { session } from '$lib/state/session.svelte';

export const init = () => {
	configureApi({
		getToken: () => session.token,
		onUnauthorized: () => {
			signOut();
			void goto(resolve('/login?expired=1'));
		}
	});
};
