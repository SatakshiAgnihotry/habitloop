import type { HabitSchedule, RecommendationType, Visibility, Weekday } from '@habitloop/ui';

export type { HabitSchedule, RecommendationType, Visibility, Weekday };

export interface ApiResponse<T> {
	success: boolean;
	message: string;
	data: T | null;
	errors: string[] | null;
}

export const ACTIVITY_CATEGORIES = [
	'Running',
	'Walking',
	'Cycling',
	'Swimming',
	'Workout',
	'Yoga',
	'Meditation',
	'Sleep',
	'Reading',
	'Hydration',
	'Nutrition',
	'Learning',
	'Other'
] as const;
export type ActivityCategory = (typeof ACTIVITY_CATEGORIES)[number];

export type LogStatus = 'Done' | 'Missed';
export type LogSource = 'Manual' | 'Wearable';
export type FrequencyType = HabitSchedule['frequencyType'];
export const TARGET_UNITS = ['km', 'minutes', 'steps'] as const;
export type TargetUnit = (typeof TARGET_UNITS)[number];

export interface UserProfile {
	id: string;
	email: string;
	displayName: string;
	timezone: string;
	interests: ActivityCategory[];
	lastActiveCommunityId: string | null;
	createdAt: string;
}

export interface AuthResponse {
	token: string;
	expiresAt: string;
	user: UserProfile;
}

export interface RegisterRequest {
	email: string;
	password: string;
	displayName: string;
	timezone?: string;
}

export interface LoginRequest {
	email: string;
	password: string;
}

export interface UpdateProfileRequest {
	displayName: string;
	timezone: string;
	interests: ActivityCategory[];
}

export interface ChallengeRef {
	challengeId: string;
	communityId: string;
}

export interface Habit {
	id: string;
	name: string;
	description: string | null;
	category: ActivityCategory;
	schedule: HabitSchedule;
	targetValue: number | null;
	targetUnit: TargetUnit | null;
	startDate: string;
	isArchived: boolean;
	createdAt: string;
	linkedChallenges: ChallengeRef[];
}

export interface CreateHabitRequest {
	name: string;
	description?: string | null;
	category: ActivityCategory;
	schedule: HabitSchedule;
	targetValue?: number | null;
	targetUnit?: TargetUnit | null;
	startDate?: string | null;
}

export type UpdateHabitRequest = Omit<CreateHabitRequest, 'schedule' | 'startDate'>;

export interface LogRequest {
	date: string;
	status: LogStatus;
	completedAt?: string | null;
}

export interface ActivityLog {
	id: string;
	habitId: string;
	date: string;
	status: LogStatus;
	source: LogSource;
	completedAt: string | null;
	localHour: number | null;
	value: number | null;
	unit: string | null;
	provider: string | null;
}

export interface TodayItem {
	habitId: string;
	name: string;
	category: ActivityCategory;
	preferredTime: string | null;
	isScheduledToday: boolean;
	status: LogStatus | null;
	logId: string | null;
	source: LogSource | null;
	weekProgress: { done: number; target: number } | null;
}

export interface Today {
	date: string;
	items: TodayItem[];
}

export type CommunityRole = 'Owner' | 'Member';

export interface Community {
	id: string;
	name: string;
	description: string | null;
	category: ActivityCategory | null;
	visibility: Visibility;
	inviteCode: string | null;
	memberCount: number;
	myRole: CommunityRole | null;
	createdAt: string;
}

export interface CreateCommunityRequest {
	name: string;
	description?: string | null;
	category?: ActivityCategory | null;
	visibility: Visibility;
}

export interface Member {
	userId: string;
	displayName: string;
	role: CommunityRole;
	joinedAt: string;
}

export interface Challenge {
	id: string;
	communityId: string;
	name: string;
	description: string | null;
	category: ActivityCategory;
	visibility: Visibility;
	startDate: string;
	endDate: string;
	targetDays: number;
	createdByUserId: string;
	participantCount: number;
	isParticipant: boolean;
	pendingInviteId: string | null;
}

export interface CreateChallengeRequest {
	name: string;
	description?: string | null;
	category: ActivityCategory;
	visibility: Visibility;
	startDate: string;
	endDate: string;
	targetDays: number;
}

export interface Invite {
	id: string;
	challengeId: string;
	challengeName: string;
	communityId: string;
	inviterUserId: string;
	inviterDisplayName: string;
	inviteeUserId: string;
	status: 'Pending' | 'Accepted' | 'Declined';
	createdAt: string;
	respondedAt: string | null;
}

export interface Provider {
	key: string;
	name: string;
	description: string;
	activityTypes: string[];
}

export interface Connection {
	id: string;
	provider: string;
	externalUserId: string;
	status: 'Connected' | 'Disconnected';
	connectedAt: string;
	disconnectedAt: string | null;
	lastEventAt: string | null;
}

export interface SimulateRequest {
	activityType?: string;
	distance?: number;
	distanceUnit?: 'km' | 'mi';
	durationMinutes?: number;
	steps?: number;
	startedAt?: string;
}

export interface RawEvent {
	id: string;
	provider: string;
	externalEventId: string;
	activityType: string | null;
	status: 'Received' | 'Processed' | 'Rejected';
	rejectionReason: string | null;
	receivedAt: string;
	processedAt: string | null;
}

export interface Summary {
	overall: {
		activeHabits: number;
		completionPct30d: number;
		doneLast30d: number;
		scheduledLast30d: number;
		bestCurrentStreak: number;
	};
	habits: {
		habitId: string;
		name: string;
		category: ActivityCategory;
		currentStreak: number;
		longestStreak: number;
		completionPct30d: number;
		doneLast30d: number;
		scheduledLast30d: number;
		lastDoneDate: string | null;
	}[];
	last30Days: { date: string; done: number; scheduled: number }[];
}

export interface HabitStats {
	habitId: string;
	name: string;
	currentStreak: number;
	longestStreak: number;
	completionPct30d: number;
	trend: { date: string; status: 'Done' | 'Missed' | 'NotScheduled' }[];
	byHourOfDay: { hour: number; done: number }[];
	byWeekday: { dayOfWeek: Weekday; done: number; missed: number; completionPct: number }[];
}

export interface Leaderboard {
	challengeId: string;
	communityId: string;
	challengeName: string;
	targetDays: number;
	entries: {
		rank: number;
		userId: string;
		displayName: string;
		daysCompleted: number;
		progressPct: number;
		isMe: boolean;
	}[];
}

export interface Cohorts {
	communityId: string;
	weeks: {
		weekStart: string;
		activeMembers: number;
		totalDone: number;
		avgDonePerActiveMember: number;
	}[];
	byCategory: { category: ActivityCategory; totalDone: number }[];
}

export type RecommendationStatus = 'New' | 'Accepted' | 'Dismissed';

export interface Recommendation {
	id: string;
	type: RecommendationType;
	habitId: string | null;
	habitName: string | null;
	challengeId: string | null;
	communityId: string | null;
	title: string;
	reason: string;
	proposedChange: { schedule: HabitSchedule } | null;
	status: RecommendationStatus;
	createdAt: string;
	respondedAt: string | null;
}
