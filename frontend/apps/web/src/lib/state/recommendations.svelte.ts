import { recommendations as api } from '$lib/api/habitloop';
import type { Recommendation } from '$lib/types';

const HABIT_TYPES = new Set(['Timing', 'Frequency', 'WeakWeekday']);

class RecommendationsState {
	items = $state<Recommendation[]>([]);
	history = $state<Recommendation[]>([]);
	loaded = $state(false);
	busyId = $state<string | null>(null);

	get forHabits(): Recommendation[] {
		return this.items.filter((r) => HABIT_TYPES.has(r.type));
	}

	get forInterests(): Recommendation[] {
		return this.items.filter((r) => !HABIT_TYPES.has(r.type));
	}

	async refresh() {
		this.items = await api.refresh();
		this.loaded = true;
	}

	async loadHistory() {
		const [accepted, dismissed] = await Promise.all([api.list('Accepted'), api.list('Dismissed')]);
		this.history = [...accepted, ...dismissed].sort((a, b) =>
			(b.respondedAt ?? '').localeCompare(a.respondedAt ?? '')
		);
	}

	async accept(id: string): Promise<Recommendation> {
		return this.answer(id, () => api.accept(id));
	}

	async dismiss(id: string): Promise<Recommendation> {
		return this.answer(id, () => api.dismiss(id));
	}

	private async answer(id: string, call: () => Promise<Recommendation>) {
		this.busyId = id;
		try {
			const result = await call();
			this.items = await api.list('New');
			this.history = [result, ...this.history.filter((r) => r.id !== id)];
			return result;
		} catch (error) {
			this.items = await api.list('New').catch(() => this.items);
			throw error;
		} finally {
			this.busyId = null;
		}
	}

	clear() {
		this.items = [];
		this.history = [];
		this.loaded = false;
	}
}

export const recommendations = new RecommendationsState();
