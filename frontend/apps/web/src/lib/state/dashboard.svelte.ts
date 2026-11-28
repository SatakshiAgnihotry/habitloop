import { errorText } from '$lib/api/client';
import { activity, analytics, habits as habitsApi, recommendations } from '$lib/api/habitloop';
import type { LogStatus, Recommendation, Summary, Today } from '$lib/types';

export const POLL_INTERVAL_MS = 10_000;
const FOLLOW_UP_MS = 1_500;

class DashboardState {
	today = $state<Today | null>(null);
	summary = $state<Summary | null>(null);
	suggestions = $state<Recommendation[]>([]);
	error = $state<string | null>(null);
	updatedAt = $state<Date | null>(null);
	busyHabitId = $state<string | null>(null);

	private running = 0;

	async refresh() {
		const [today, summary, suggestions] = await Promise.allSettled([
			activity.today(),
			analytics.summary(),
			recommendations.list('New')
		]);
		if (today.status === 'fulfilled') this.today = today.value;
		if (summary.status === 'fulfilled') this.summary = summary.value;
		if (suggestions.status === 'fulfilled') this.suggestions = suggestions.value;
		const failed = [today, summary, suggestions].find((r) => r.status === 'rejected');
		this.error = failed ? errorText((failed as PromiseRejectedResult).reason) : null;
		this.updatedAt = new Date();
	}

	start(intervalMs = POLL_INTERVAL_MS): () => void {
		this.running++;
		void this.refresh();
		const timer = setInterval(() => {
			if (typeof document === 'undefined' || !document.hidden) void this.refresh();
		}, intervalMs);
		return () => {
			clearInterval(timer);
			this.running--;
		};
	}

	async log(habitId: string, status: LogStatus) {
		if (!this.today) return;
		this.busyHabitId = habitId;
		try {
			await habitsApi.log(habitId, { date: this.today.date, status });
			await this.refresh();
			setTimeout(() => {
				if (this.running > 0) void this.refresh();
			}, FOLLOW_UP_MS);
		} finally {
			this.busyHabitId = null;
		}
	}

	clear() {
		this.today = null;
		this.summary = null;
		this.suggestions = [];
		this.error = null;
		this.updatedAt = null;
	}
}

export const dashboard = new DashboardState();
