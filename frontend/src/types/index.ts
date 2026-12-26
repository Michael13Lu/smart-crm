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

export interface ManagedUser extends User {
  isLockedOut: boolean;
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
  relatedProject?: { id: string; name: string };
  /** The business in the outreach funnel the task is about. */
  relatedProspect?: { id: string; name: string } | null;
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
  | "Found" | "Clarifying" | "BidSent" | "Agreed" | "InProgress" | "Delivered" | "Paid" | "Lost";

export type PrepaymentStatus = "None" | "Requested" | "Reserved" | "Received";

export type LogEntryType =
  | "WorkReport" | "Meeting" | "ClientMessage" | "ChangeRequest" | "Note"
  | "StatusChange" | "Question" | "Payment";

export type QuestionStatus = "Open" | "Answered" | "Dropped";

export type ResourceKind =
  | "Repository" | "Documentation" | "Staging" | "Production" | "Delivery" | "Credentials" | "Other";

export type ReminderKind = "ResponseDeadline" | "FollowUp" | "DeliveryDeadline" | "PaymentDue";

export interface ProjectMetrics {
  estimateHours: number;   // planned
  estimateTotal: number;
  loggedHours: number;     // actual
  estimateUsedPercent?: number | null;
  hoursVariancePercent?: number | null;
  effectiveHourlyRate?: number | null;
  changeRequests: number;
  openQuestions: number;
}

export interface NearestDate {
  label: string;
  date: string;
}

export interface ProjectSummary {
  id: string;
  title: string;
  status: ProjectStatus;
  platform?: string | null;
  currency: string;
  clientBudget?: number | null;
  clientBudgetMax?: number | null;
  agreedPrice?: number | null;
  paidAmount?: number | null;
  nextAction?: string | null;
  progressPercent: number;
  dueDate?: string | null;
  nearestDate?: NearestDate | null;
  missingToStart: string[];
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

export interface ProjectQuestion {
  id: string;
  text: string;
  status: QuestionStatus;
  answer?: string | null;
  askedAt: string;
  resolvedAt?: string | null;
}

export interface ProjectResource {
  id: string;
  kind: ResourceKind;
  title: string;
  url?: string | null;
  note?: string | null;
  createdAt: string;
}

export interface Reminder {
  id: string;
  kind: ReminderKind;
  dueAt: string;
  remindAt: string;
  status: "Scheduled" | "Read";
  isDue: boolean;
  isOverdue: boolean;
  readAt?: string | null;
  projectId: string;
  projectTitle: string;
}

export interface ProjectDetail extends ProjectSummary {
  requirements?: string | null;
  expectedResult?: string | null;
  projectUrl?: string | null;
  technologies?: string | null;
  hourlyRate: number;
  prepaymentStatus: PrepaymentStatus;
  prepaymentAmount?: number | null;
  plannedHours?: number | null;
  estimateApprovedAt?: string | null;
  responseDeadline?: string | null;
  bidSentAt?: string | null;
  nextContactAt?: string | null;
  startDate?: string | null;
  deliveredAt?: string | null;
  expectedPaymentAt?: string | null;
  paidAt?: string | null;
  completedAt?: string | null;
  retrospective?: string | null;
  estimateItems: EstimateItem[];
  questions: ProjectQuestion[];
  resources: ProjectResource[];
  reminders: Reminder[];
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
  /** One row per currency — money is never summed across currencies. */
  money: CurrencyMoney[];
}

export interface CurrencyMoney {
  currency: string;
  received: number;
  awaitingPayment: number;
  inProgress: number;
  avgEffectiveHourlyRate?: number | null;
}

export interface AgendaItem {
  kind: ReminderKind | "Task" | "JobDeadline" | "JobInterview" | "JobFollowUp" | "JobNextStep";
  title: string;
  subtitle?: string | null;
  date?: string | null;
  isOverdue: boolean;
  projectId?: string | null;
  reminderId?: string | null;
  taskId?: string | null;
  /** A job application in Find job. */
  vacancyId?: string | null;
}

export interface Agenda {
  overdue: AgendaItem[];
  today: AgendaItem[];
  awaitingReply: ProjectSummary[];
  awaitingPayment: ProjectSummary[];
}

/** All editable card fields; the edit form always sends the full set (null clears). */
export interface ProjectInput {
  title: string;
  requirements?: string | null;
  expectedResult?: string | null;
  nextAction?: string | null;
  status?: ProjectStatus;
  platform?: string | null;
  projectUrl?: string | null;
  technologies?: string | null;
  currency?: string;
  hourlyRate?: number | null;
  clientBudget?: number | null;
  clientBudgetMax?: number | null;
  agreedPrice?: number | null;
  prepaymentStatus?: PrepaymentStatus;
  prepaymentAmount?: number | null;
  plannedHours?: number | null;
  responseDeadline?: string | null;
  nextContactAt?: string | null;
  startDate?: string | null;
  dueDate?: string | null;
  expectedPaymentAt?: string | null;
  leadId?: string | null;
}

// ── Work timer ────────────────────────────────────────────────
export interface WorkTimer {
  projectId: string;
  projectTitle: string;
  startedAt: string;
}

export interface TimerStopResult {
  projectId: string;
  hours: number;
  logged: boolean; // false when it ran under a minute
}

// ── Reports ───────────────────────────────────────────────────
export interface MonthIncome {
  month: string; // yyyy-MM (UTC)
  currency: string;
  received: number;
  payments: number;
  hours: number;
  ordersPaid: number;
}

export interface Outstanding {
  currency: string;
  awaitingPayment: number;
  awaitingOrders: number;
  overdue: number;
  overdueOrders: number;
}

export interface PaymentRow {
  date: string;
  projectId: string;
  projectTitle: string;
  client?: string | null;
  currency: string;
  amount: number;
  summary: string;
  note?: string | null;
}

export interface IncomeReport {
  fromMonth: string;
  toMonth: string;
  currencies: string[];
  months: MonthIncome[];
  outstanding: Outstanding[];
  payments: PaymentRow[];
}
