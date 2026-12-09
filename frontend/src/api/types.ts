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
  /** Exactly 3 characters (backend CHAR(3)). */
  code: string;
}

export interface CreateBranchRequest {
  name: string;
  code: string;
}

export interface Program {
  id: string;
  name: string;
  createdAtUtc: string;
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

export interface StudentDetails {
  student: Student;
  courses: StudentCourse[];
  /** SUM of non-reversed payments (server). */
  netPaidAmount: Taka;
  /** totalPayable − netPaidAmount (server; negative = credit). */
  dueAmount: Taka;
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
  courses: StudentCourse[];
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
}

export interface Payment {
  id: string;
  studentId: string;
  branchId: string;
  /** CHAR(10): 3-char branch code + 7-digit gapless sequence. */
  receiptNo: string;
  amount: Taka;
  receivedAtUtc: string;
  createdAtUtc: string;
  idempotencyKey: string;
  isReversed: boolean;
  reversal: PaymentReversal | null;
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

export interface DailyCollection {
  branchId: string;
  /** Dhaka business date, YYYY-MM-DD. */
  date: string;
  fromUtcInclusive: string;
  toUtcExclusive: string;
  /** Posted (non-reversed) payments only. */
  totalCollectedAmount: Taka;
  postedCount: number;
  reversedCount: number;
  reversedAmount: Taka;
  payments: Payment[];
}

/** Backend paging envelope (`PagedResponse<T>`). */
export interface PagedResponse<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}
