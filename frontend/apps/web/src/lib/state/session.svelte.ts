import { browser } from '$app/environment';
import { browserTimezone } from '$lib/dates';
import type { AuthResponse, UserProfile } from '$lib/types';

const STORAGE_KEY = 'habitloop:session';

interface StoredSession {
	token: string;
	expiresAt: string;
	user: UserProfile;
}

function isExpired(expiresAt: string | null): boolean {
	return !expiresAt || new Date(expiresAt).getTime() <= Date.now();
}

function loadInitial(): StoredSession | null {
	if (!browser) return null;
	try {
		const raw = localStorage.getItem(STORAGE_KEY);
		if (!raw) return null;
		const stored = JSON.parse(raw) as StoredSession;
		if (!stored.token || isExpired(stored.expiresAt)) {
			localStorage.removeItem(STORAGE_KEY);
			return null;
		}
		return stored;
	} catch {
		return null;
	}
}

class SessionState {
	token = $state<string | null>(null);
	expiresAt = $state<string | null>(null);
	user = $state<UserProfile | null>(null);

	constructor() {
		const stored = loadInitial();
		if (stored) {
			this.token = stored.token;
			this.expiresAt = stored.expiresAt;
			this.user = stored.user;
		}
	}

	get isLoggedIn(): boolean {
		return !!this.token && !isExpired(this.expiresAt);
	}

	get timezone(): string {
		return this.user?.timezone ?? browserTimezone();
	}

	signIn(auth: AuthResponse) {
		this.token = auth.token;
		this.expiresAt = auth.expiresAt;
		this.user = auth.user;
		this.persist();
	}

	setUser(user: UserProfile) {
		this.user = user;
		this.persist();
	}

	signOut() {
		this.token = null;
		this.expiresAt = null;
		this.user = null;
		if (browser) localStorage.removeItem(STORAGE_KEY);
	}

	private persist() {
		if (!browser || !this.token || !this.expiresAt || !this.user) return;
		const stored: StoredSession = { token: this.token, expiresAt: this.expiresAt, user: this.user };
		localStorage.setItem(STORAGE_KEY, JSON.stringify(stored));
	}
}

export const session = new SessionState();
