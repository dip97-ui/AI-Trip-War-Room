export type UserRole = 'Viewer' | 'Planner' | 'Leader' | 'Admin';
export type LifecycleStage = 'Drafting' | 'Voting' | 'Locked';

export interface User {
  id: string;
  email: string;
  displayName: string;
  role: UserRole;
  budgetCeiling: number;
  dietaryTags: string[];
}

export interface AuthResponse {
  accessToken: string;
  refreshToken: string;
  expiresInSeconds: number;
  user: User;
}

export interface TripParticipant {
  userId: string;
  displayName: string;
  role: 'Viewer' | 'Planner';
  isLeader: boolean;
  budgetCeiling: number;
  dietaryTags: string[];
}

export interface DestinationCatalogueEntry {
  destination: string;
  venueCount: number;
}

export interface Trip {
  tripId: string;
  destination: string;
  startDate: string;
  endDate: string;
  dayCount: number;
  totalBudget: number;
  maxParticipants: number;
  status: 'Drafting' | 'Live' | 'Finalized';
  inviteCode: string;
  leaderUserId: string;
  participants: TripParticipant[];
}

export interface ItineraryItem {
  itemId: string;
  venueId: string;
  venueName: string;
  category: string;
  pricePerPerson: number;
  dayIndex: number;
  startTime: string;
  endTime: string;
  lifecycleStage: LifecycleStage;
  positionVersion: number;
  pinnedByUserId: string;
}

export interface BudgetShare {
  userId: string;
  displayName: string;
  total: number;
  ceiling: number;
  overCeiling: boolean;
}

export interface BudgetSummary {
  totalBudget: number;
  plannedTotal: number;
  remaining: number;
  perPerson: BudgetShare[];
  overBudget: boolean;
}

export interface Conflict {
  type: 'Overlap' | 'BudgetBreach';
  itemIds: string[];
  details: string;
}

export interface Vote {
  voteId: string;
  dayIndex: number;
  slotStart: string;
  closesAt: string;
  status: 'Open' | 'Resolved';
  candidateItemIds: string[];
  winningItemId: string | null;
  tally: Record<string, number>;
}

export interface BoardSnapshot {
  tripId: string;
  destination: string;
  items: ItineraryItem[];
  budget: BudgetSummary;
  conflicts: Conflict[];
  votes: Vote[];
  connectedParticipants: string[];
  serverTime: string;
}

export interface ChatMessage {
  messageId: string;
  userId: string | null;
  type: 'Chat' | 'AiAnswer' | 'System' | 'Conflict';
  body: string;
  ts: string;
}

export interface Venue {
  venueId: string;
  name: string;
  category: string;
  pricePerPerson: number;
  dietaryTags: string[];
  hours: { open: string; close: string };
  rating: number;
  description: string;
  distanceKm: number | null;
}

export interface ConciergeAnswer {
  answer: string;
  suggestedVenueId: string | null;
  sourceEvents: string[];
  candidates: { venueId: string; name: string; pricePerPerson: number; dietaryTags: string[]; distanceKm: number }[];
  rejected: { venueId: string; name: string; reasons: string[] }[];
  generator: string;
}
