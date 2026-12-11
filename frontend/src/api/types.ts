/**
 * Shared API contract types — mirror the backend DTOs in
 * `backend/src/Ledger.Api/Contracts/` and the required database schema
 * (backend is the source of truth).
 *
 * Money rule: every money field is whole Taka (backend `long`/`bigint`,
 * serialized as a JSON integer). `discountPercent` is a backend `decimal`
 * percentage (0–100, NUMERIC(5,2)). Timestamps are UTC instants; display
 * in Asia/Dhaka via `utils/dhakaTime.ts`. Fees/discounts/payables and
 * balances are server-computed snapshots — never recalculate them here
 * (the admission screen shows a labelled preview only).
 */

import type { Taka } from '../utils/money';

/** RFC 7807 ProblemDetails (ASP.NET Core default shape). */
export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  traceId?: string;
  /** Validation errors keyed by field name (400 responses). */
  errors?: Record<string, string[]>;
  [extension: string]: unknown;
}

// ---------------------------------------------------------------------------
// Branches, programs & courses
// ---------------------------------------------------------------------------

export interface Branch {
  id: string;
  name: string;
  /** Exactly 3 numeric digits (backend CHAR(3)); prefix of every receipt number. */
  code: string;
}

export interface CreateBranchRequest {
  name: string;
  code: string;
}

export interface ProgramCourse {
  id: string;
  name: string;
  feeAmount: Taka;
}

export interface Program {
  id: string;
  name: string;
  /** Courses embedded by the backend program responses. */
  courses: ProgramCourse[];
  /** False for soft-archived programs (hidden from active lists/admissions). */
  isActive: boolean;
}

export interface CreateProgramCourseRequest {
  name: string;
  /** JSON field `fee` on the backend; whole Taka, must be positive. */
  fee: number;
}

export interface CreateProgramRequest {
  name: string;
  /** At least one course is required by the API. */
  courses: CreateProgramCourseRequest[];
}

export interface Course {
  id: string;
  programId: string;
  name: string;
  /** Whole Taka (backend column `fee`). */
  feeAmount: Taka;
}

export interface CreateCourseRequest {
  programId: string;
  name: string;
  /** Whole Taka. */
  feeAmount: Taka;
}

// ---------------------------------------------------------------------------
// Students & admissions
// ---------------------------------------------------------------------------

export interface Student {
  id: string;
  name: string;
  mobile: string;
  programId: string;
  branchId: string;
  /** Decimal percentage 0–100. */
  discountPercent: number;
  /** Admission-time snapshotted totals, whole Taka. */
  totalFee: Taka;
  totalDiscount: Taka;
  totalPayable: Taka;
  createdAtUtc: string;
}

export interface StudentCourse {
  id: string;
  studentId: string;
  courseId: string;
  /** Snapshotted at admission. */
  courseName: string;
  feeAmount: Taka;
  discountAmount: Taka;
  payableAmount: Taka;
}

/** One payment-history row from student details (reversals included). */
export interface PaymentHistoryItem {
  id: string;
  receiptNo: string;
  amount: Taka;
  receivedAtUtc: string;
  branchId: string;
  branchName: string;
  isReversed: boolean;
  reversalReason: string | null;
  reversedAtUtc: string | null;
}

export interface StudentDetails {
  student: Student;
  courses: StudentCourse[];
  /** SUM of non-reversed payments (server). */
  netPaidAmount: Taka;
  /** totalPayable − netPaidAmount (server; negative = credit). */
  dueAmount: Taka;
  /** Aliases of netPaidAmount/dueAmount sent by the backend. */
  totalPaid: Taka;
  due: Taka;
  /** Server payment history (newest relevant ordering from the API). */
  payments: PaymentHistoryItem[];
}

/** Student list row: student fields plus names and SQL-computed money state. */
export interface StudentListItem extends Student {
  programName: string;
  branchName: string;
  /** SUM of non-reversed payments (server). */
  totalPaid: Taka;
  /** totalPayable − totalPaid (server; negative = credit). */
  due: Taka;
}

export interface CreateAdmissionRequest {
  branchId: string;
  programId: string;
  name: string;
  mobile: string;
  courseIds: string[];
  discountPercent: number;
}

export interface AdmissionResponse {
  student: Student;
  program: Program;
  branch: Branch;
  courses: StudentCourse[];
  /** Server total payable at admission (= student.totalPayable). */
  initialDueAmount: Taka;
}

// ---------------------------------------------------------------------------
// Payments & reversals
// ---------------------------------------------------------------------------

export interface PaymentReversal {
  id: string;
  paymentId: string;
  reason: string;
  reversedAtUtc: string;
  idempotencyKey: string;
  /** Present on reversal-collection responses: updated money state. */
  studentId?: string;
  totalPaid?: Taka;
  due?: Taka;
}

/** Student snapshot included in payment-collection responses. */
export interface PaymentStudentSnapshot {
  id: string;
  name: string;
  mobile: string;
}

/** Branch snapshot included in payment-collection responses. */
export interface PaymentBranchSnapshot {
  id: string;
  name: string;
  code: string;
}

export interface Payment {
  id: string;
  studentId: string;
  branchId: string;
  /** CHAR(10): 3-char branch code + 7-digit gapless sequence. */
  receiptNo: string;
  amount: Taka;
  receivedAtUtc: string;
  /** Same instant as receivedAtUtc (assignment name). */
  receivedAt: string;
  createdAtUtc: string;
  idempotencyKey: string;
  isReversed: boolean;
  reversal: PaymentReversal | null;
  /** Present only on POST /api/payments responses (updated money state). */
  student?: PaymentStudentSnapshot | null;
  branch?: PaymentBranchSnapshot | null;
  totalPaid?: Taka | null;
  due?: Taka | null;
}

export interface CreatePaymentRequest {
  studentId: string;
  branchId: string;
  /** Whole Taka, must be > 0 and <= outstanding due (validated by the server). */
  amount: Taka;
  idempotencyKey: string;
  receivedAtUtc?: string;
}

export interface CreateReversalRequest {
  reason: string;
  idempotencyKey: string;
}

// ---------------------------------------------------------------------------
// Daily collection & paging
// ---------------------------------------------------------------------------

/** One reversal made on the requested Dhaka day (attributed by reversed_at). */
export interface DailyReversal {
  reversalId: string;
  paymentId: string;
  receiptNo: string;
  reason: string;
  reversedAtUtc: string;
  amount: Taka;
  studentId: string;
  studentName: string;
}

export interface DailyCollection {
  branchId: string;
  /** Dhaka business date, YYYY-MM-DD. */
  date: string;
  fromUtcInclusive: string;
  toUtcExclusive: string;
  /** Gross sum of payments received on the Dhaka date (server). */
  totalCollectedAmount: Taka;
  /** Received-and-not-reversed count (backward-compatible field). */
  postedCount: number;
  /** Reversals made on this date (by reversed_at). */
  reversedCount: number;
  /** Mirrors totalReversedAmount (backward-compatible field). */
  reversedAmount: Taka;
  /** Payments received on this date. */
  payments: Payment[];
  /** Sum of reversals made on this date in this branch (server). */
  totalReversedAmount: Taka;
  /** totalCollectedAmount − totalReversedAmount (server; may be negative). */
  netAmount: Taka;
  /** Payments received on this date. */
  receiptCount: number;
  /** Reversals made on this date in this branch. */
  reversals: DailyReversal[];
}

/** One program row of the branch due report (positive dues only). */
export interface BranchDueProgram {
  programId: string;
  programName: string;
  /** Students in this program with a positive outstanding due. */
  studentCount: number;
  /** Sum of positive outstanding dues in this program (whole Taka, server). */
  totalDueAmount: Taka;
}

/** Branch outstanding-dues report (server-aggregated; never cached). */
export interface BranchDueReport {
  branchId: string;
  branchName: string;
  branchCode: string;
  /** Branch total outstanding due (whole Taka, server). */
  totalDueAmount: Taka;
  /** Students in the branch with a positive outstanding due. */
  studentCount: number;
  programs: BranchDueProgram[];
}

/** Backend paging envelope (`PagedResponse<T>`). */
export interface PagedResponse<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}
