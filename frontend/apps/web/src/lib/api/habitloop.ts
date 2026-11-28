import { api } from './client';
import type {
	ActivityLog,
	AuthResponse,
	Challenge,
	Cohorts,
	Community,
	Connection,
	CreateChallengeRequest,
	CreateCommunityRequest,
	CreateHabitRequest,
	Habit,
	HabitSchedule,
	HabitStats,
	Invite,
	Leaderboard,
	LoginRequest,
	LogRequest,
	Member,
	Provider,
	RawEvent,
	Recommendation,
	RecommendationStatus,
	RegisterRequest,
	SimulateRequest,
	Summary,
	Today,
	UpdateHabitRequest,
	UpdateProfileRequest,
	UserProfile
} from '$lib/types';

const id = encodeURIComponent;

function query(params: Record<string, string | number | boolean | null | undefined>): string {
	const search = new URLSearchParams();
	for (const [key, value] of Object.entries(params)) {
		if (value !== null && value !== undefined && value !== '') search.set(key, String(value));
	}
	const text = search.toString();
	return text ? `?${text}` : '';
}

export const auth = {
	register: (body: RegisterRequest) =>
		api<AuthResponse>('/auth/register', { method: 'POST', body, auth: false }),
	login: (body: LoginRequest) =>
		api<AuthResponse>('/auth/login', { method: 'POST', body, auth: false })
};

export const users = {
	me: () => api<UserProfile>('/users/me'),
	update: (body: UpdateProfileRequest) => api<UserProfile>('/users/me', { method: 'PUT', body }),
	setActiveCommunity: (communityId: string | null) =>
		api<UserProfile>('/users/me/active-community', { method: 'PUT', body: { communityId } })
};

export const habits = {
	list: (includeArchived = false) => api<Habit[]>(`/habits${query({ includeArchived })}`),
	get: (habitId: string) => api<Habit>(`/habits/${id(habitId)}`),
	create: (body: CreateHabitRequest) => api<Habit>('/habits', { method: 'POST', body }),
	update: (habitId: string, body: UpdateHabitRequest) =>
		api<Habit>(`/habits/${id(habitId)}`, { method: 'PUT', body }),
	archive: (habitId: string) => api<null>(`/habits/${id(habitId)}`, { method: 'DELETE' }),
	setSchedule: (habitId: string, schedule: HabitSchedule) =>
		api<Habit>(`/habits/${id(habitId)}/schedule`, { method: 'PUT', body: schedule }),
	log: (habitId: string, body: LogRequest) =>
		api<ActivityLog>(`/habits/${id(habitId)}/logs`, { method: 'POST', body }),
	logs: (habitId: string, from?: string, to?: string) =>
		api<ActivityLog[]>(`/habits/${id(habitId)}/logs${query({ from, to })}`),
	linkChallenge: (habitId: string, challengeId: string) =>
		api<Habit>(`/habits/${id(habitId)}/challenges/${id(challengeId)}`, { method: 'POST' }),
	unlinkChallenge: (habitId: string, challengeId: string) =>
		api<Habit>(`/habits/${id(habitId)}/challenges/${id(challengeId)}`, { method: 'DELETE' })
};

export const activity = {
	today: (date?: string) => api<Today>(`/activity/today${query({ date })}`)
};

export const communities = {
	mine: () => api<Community[]>('/communities'),
	discover: (category?: string | null) =>
		api<Community[]>(`/communities/discover${query({ category })}`),
	create: (body: CreateCommunityRequest) =>
		api<Community>('/communities', { method: 'POST', body }),
	get: (communityId: string) => api<Community>(`/communities/${id(communityId)}`),
	members: (communityId: string) => api<Member[]>(`/communities/${id(communityId)}/members`),
	join: (communityId: string) =>
		api<Community>(`/communities/${id(communityId)}/join`, { method: 'POST' }),
	joinByCode: (inviteCode: string) =>
		api<Community>('/communities/join-by-code', { method: 'POST', body: { inviteCode } })
};

export const challenges = {
	feed: (communityId: string) => api<Challenge[]>('/challenges', { communityId }),
	get: (communityId: string, challengeId: string) =>
		api<Challenge>(`/challenges/${id(challengeId)}`, { communityId }),
	create: (communityId: string, body: CreateChallengeRequest) =>
		api<Challenge>('/challenges', { method: 'POST', body, communityId }),
	join: (communityId: string, challengeId: string) =>
		api<Challenge>(`/challenges/${id(challengeId)}/join`, { method: 'POST', communityId }),
	invite: (communityId: string, challengeId: string, inviteeUserId: string) =>
		api<Invite>(`/challenges/${id(challengeId)}/invites`, {
			method: 'POST',
			body: { inviteeUserId },
			communityId
		})
};

export const invites = {
	mine: (communityId: string) => api<Invite[]>('/invites', { communityId }),
	accept: (communityId: string, inviteId: string) =>
		api<Challenge>(`/invites/${id(inviteId)}/accept`, { method: 'POST', communityId }),
	decline: (communityId: string, inviteId: string) =>
		api<Invite>(`/invites/${id(inviteId)}/decline`, { method: 'POST', communityId })
};

export const integrations = {
	providers: () => api<Provider[]>('/integrations/providers'),
	mine: () => api<Connection[]>('/integrations'),
	connect: (provider: string) =>
		api<Connection>('/integrations/connect', { method: 'POST', body: { provider } }),
	disconnect: (connectionId: string) =>
		api<Connection>(`/integrations/${id(connectionId)}`, { method: 'DELETE' }),
	events: (limit = 20) => api<RawEvent[]>(`/integrations/events${query({ limit })}`),
	simulate: (connectionId: string, body: SimulateRequest = {}) =>
		api<RawEvent>(`/integrations/${id(connectionId)}/simulate`, { method: 'POST', body })
};

export const analytics = {
	summary: () => api<Summary>('/analytics/me/summary'),
	habit: (habitId: string) => api<HabitStats>(`/analytics/habits/${id(habitId)}`),
	leaderboard: (communityId: string, challengeId: string) =>
		api<Leaderboard>(`/analytics/challenges/${id(challengeId)}/leaderboard`, { communityId }),
	cohorts: (communityId: string, weeks = 6) =>
		api<Cohorts>(`/analytics/communities/${id(communityId)}/cohorts${query({ weeks })}`)
};

export const recommendations = {
	list: (status?: RecommendationStatus) =>
		api<Recommendation[]>(`/recommendations${query({ status })}`),
	refresh: () => api<Recommendation[]>('/recommendations/refresh', { method: 'POST' }),
	accept: (recommendationId: string) =>
		api<Recommendation>(`/recommendations/${id(recommendationId)}/accept`, { method: 'POST' }),
	dismiss: (recommendationId: string) =>
		api<Recommendation>(`/recommendations/${id(recommendationId)}/dismiss`, { method: 'POST' })
};
