import { habits as habitsApi } from '$lib/api/habitloop';
import type { Habit } from '$lib/types';

class HabitsState {
	items = $state<Habit[]>([]);
	loaded = $state(false);

	get active(): Habit[] {
		return this.items.filter((h) => !h.isArchived);
	}

	byId(id: string): Habit | undefined {
		return this.items.find((h) => h.id === id);
	}

	async load() {
		this.items = await habitsApi.list(true);
		this.loaded = true;
	}

	upsert(habit: Habit) {
		const others = this.items.filter((h) => h.id !== habit.id);
		this.items = [...others, habit].sort((a, b) => a.createdAt.localeCompare(b.createdAt));
	}

	clear() {
		this.items = [];
		this.loaded = false;
	}
}

export const habits = new HabitsState();
