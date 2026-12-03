// ── Auth ──────────────────────────────────────────────────────
export type UserRole = "Admin" | "Manager" | "Viewer";

export interface User {
  id: string;
  email: string;
  fullName: string;
  role: UserRole;
  isActive: boolean;
  createdAt: string;
}

export interface AuthResponse {
  token: string;
  email: string;
  fullName: string;
  role: string;
  expiresAt: string;
}

// ── Leads ─────────────────────────────────────────────────────
export type LeadStatus = "New" | "Contacted" | "Qualified" | "Lost";

export interface AssignedUser {
  id: string;
  fullName: string;
  email: string;
}

export interface Lead {
  id: string;
  name: string;
  email: string;
  phone?: string;
  company?: string;
  source?: string;
  notes?: string;
  status: LeadStatus;
  assignedTo?: AssignedUser;
  createdAt: string;
  updatedAt: string;
}

// ── Deals ─────────────────────────────────────────────────────
export type DealStage = "New" | "Contacted" | "Negotiation" | "ClosedWon" | "ClosedLost";

export interface Deal {
  id: string;
  title: string;
  value: number;
  stage: DealStage;
  notes?: string;
  closingDate?: string;
  assignedTo?: AssignedUser;
  lead?: { id: string; name: string; company?: string };
  createdAt: string;
  updatedAt: string;
}

// ── Tasks ─────────────────────────────────────────────────────
export type TaskStatus = "Pending" | "InProgress" | "Done";
export type TaskPriority = "Low" | "Medium" | "High";

export interface Task {
  id: string;
  title: string;
  description?: string;
  status: TaskStatus;
  priority: TaskPriority;
  dueDate?: string;
  assignedTo?: AssignedUser;
  relatedLead?: { id: string; name: string };
  relatedDeal?: { id: string; name: string };
  createdAt: string;
  updatedAt: string;
}

// ── Dashboard ─────────────────────────────────────────────────
export interface DashboardStats {
  totalLeads: number;
  newLeads: number;
  qualifiedLeads: number;
  totalDeals: number;
  totalRevenue: number;
  pipelineValue: number;
  dealsByStage: { stage: string; count: number; value: number }[];
  pendingTasks: number;
  overdueTasks: number;
  recentActivity: ActivityLog[];
}

export interface ActivityLog {
  id: string;
  action: string;
  entityType: string;
  entityId: string;
  entityName: string;
  performedBy: string;
  createdAt: string;
}

// ── Projects (client orders) ──────────────────────────────────
export type ProjectStatus =
  | "Bid" | "Estimating" | "Approved" | "InProgress" | "Review" | "Completed" | "Cancelled";

export type LogEntryType = "WorkReport" | "Meeting" | "ClientMessage" | "ChangeRequest" | "Note";

export interface ProjectMetrics {
  estimateHours: number;
  estimateTotal: number;
  loggedHours: number;
  estimateUsedPercent?: number | null;
  hoursVariancePercent?: number | null;
  effectiveHourlyRate?: number | null;
  changeRequests: number;
}

export interface ProjectSummary {
  id: string;
  title: string;
  status: ProjectStatus;
  platform?: string;
  currency: string;
  clientBudget?: number | null;
  agreedPrice?: number | null;
  progressPercent: number;
  dueDate?: string | null;
  lead?: { id: string; name: string; company?: string } | null;
  metrics: ProjectMetrics;
  createdAt: string;
  updatedAt: string;
}

export interface EstimateItem {
  id: string;
  title: string;
  description?: string | null;
  hours: number;
  rate?: number | null;
  effectiveRate: number;
  total: number;
  sortOrder: number;
}

export interface LogEntry {
  id: string;
  type: LogEntryType;
  date: string;
  summary: string;
  details?: string | null;
  hours: number;
  progressPercent?: number | null;
  createdBy?: string | null;
  createdAt: string;
}

export interface ProjectDetail extends Omit<ProjectSummary, "platform"> {
  platform?: string | null;
  requirements?: string | null;
  projectUrl?: string | null;
  hourlyRate: number;
  estimateApprovedAt?: string | null;
  startDate?: string | null;
  completedAt?: string | null;
  retrospective?: string | null;
  estimateItems: EstimateItem[];
  logEntries: LogEntry[];
}

export interface ProjectInsights {
  totalProjects: number;
  activeProjects: number;
  completedProjects: number;
  bidsSent: number;
  bidsWon: number;
  bidsLost: number;
  winRatePercent?: number | null;
  avgHoursVariancePercent?: number | null;
  avgEffectiveHourlyRate?: number | null;
  revenueCompleted: number;
  revenueInProgress: number;
}

export interface ProjectInput {
  title?: string;
  requirements?: string;
  status?: ProjectStatus;
  platform?: string;
  projectUrl?: string;
  currency?: string;
  hourlyRate?: number;
  clientBudget?: number;
  agreedPrice?: number;
  progressPercent?: number;
  startDate?: string;
  dueDate?: string;
  retrospective?: string;
  leadId?: string;
}
