export type Weekday = 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday' | 'Sunday';
export type FrequencyType = 'Daily' | 'SpecificDays' | 'TimesPerWeek';
export type Visibility = 'Public' | 'Private';
export type RecommendationType = 'Timing' | 'Frequency' | 'WeakWeekday' | 'Challenge' | 'Community';
export type RecommendationStatus = 'New' | 'Accepted' | 'Dismissed';
export type DayStatus = 'Done' | 'Missed' | 'NotScheduled';

export interface HabitSchedule {
  frequencyType: FrequencyType;
  daysOfWeek?: Weekday[] | null;
  timesPerWeek?: number | null;
  preferredTime?: string | null;
}

export interface ActivityOverview {
  activeHabits: number;
  completionPct30d: number;
  doneLast30d: number;
  scheduledLast30d: number;
  bestCurrentStreak: number;
}

export interface ChallengeCardData {
  id: string;
  name: string;
  description?: string | null;
  category: string;
  visibility: Visibility;
  startDate: string;
  endDate: string;
  targetDays: number;
  participantCount: number;
  isParticipant: boolean;
  pendingInviteId?: string | null;
}

export interface PartnerProvider {
  key: string;
  name: string;
  description: string;
  activityTypes: string[];
}

export interface PartnerConnection {
  id: string;
  externalUserId: string;
  status: 'Connected' | 'Disconnected';
  connectedAt: string;
  lastEventAt?: string | null;
}

export interface RecommendationCardData {
  id: string;
  type: RecommendationType;
  title: string;
  reason: string;
  habitName?: string | null;
  proposedChange?: { schedule: HabitSchedule } | null;
  status: RecommendationStatus;
}

export interface ChartPoint {
  label: string;
  value?: number;
  target?: number;
  status?: DayStatus;
  title?: string;
}
