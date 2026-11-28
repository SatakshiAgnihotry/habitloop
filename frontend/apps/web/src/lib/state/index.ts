import { community } from './community.svelte';
import { dashboard } from './dashboard.svelte';
import { habits } from './habits.svelte';
import { recommendations } from './recommendations.svelte';
import { session } from './session.svelte';

export function signOut() {
	session.signOut();
	community.clear();
	habits.clear();
	dashboard.clear();
	recommendations.clear();
}
