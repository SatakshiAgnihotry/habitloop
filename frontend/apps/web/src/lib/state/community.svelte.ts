import { browser } from '$app/environment';
import { invalidate } from '$app/navigation';
import { communities, users } from '$lib/api/habitloop';
import type { Community } from '$lib/types';
import { session } from './session.svelte';

export const COMMUNITY_DEPENDENCY = 'hl:community';
const STORAGE_KEY = 'habitloop:active-community';

function storedActiveId(): string | null {
	if (!browser) return null;
	try {
		return localStorage.getItem(STORAGE_KEY);
	} catch {
		return null;
	}
}

class CommunityState {
	list = $state<Community[]>([]);
	activeId = $state<string | null>(null);
	loaded = $state(false);

	get active(): Community | null {
		return this.list.find((c) => c.id === this.activeId) ?? null;
	}

	async load() {
		this.list = await communities.mine();
		const candidates = [this.activeId, storedActiveId(), session.user?.lastActiveCommunityId];
		const pick = candidates.find((id) => id && this.list.some((c) => c.id === id));
		this.activeId = pick ?? this.list[0]?.id ?? null;
		this.persist();
		this.loaded = true;
	}

	async setActive(id: string | null) {
		if (id === this.activeId) return;
		this.activeId = id;
		this.persist();
		users
			.setActiveCommunity(id)
			.then((user) => session.setUser(user))
			.catch(() => {
			});
		await invalidate(COMMUNITY_DEPENDENCY);
	}

	async add(community: Community) {
		this.list = [...this.list.filter((c) => c.id !== community.id), community].sort((a, b) =>
			a.name.localeCompare(b.name)
		);
		if (!this.activeId) await this.setActive(community.id);
	}

	clear() {
		this.list = [];
		this.activeId = null;
		this.loaded = false;
		if (browser) localStorage.removeItem(STORAGE_KEY);
	}

	private persist() {
		if (!browser) return;
		if (this.activeId) localStorage.setItem(STORAGE_KEY, this.activeId);
		else localStorage.removeItem(STORAGE_KEY);
	}
}

export const community = new CommunityState();
