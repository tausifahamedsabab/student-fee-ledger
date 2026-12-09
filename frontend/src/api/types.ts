/**
 * Shared API contract types — mirror the backend DTOs in
 * `backend/src/Ledger.Api/Contracts/` (the backend is the source of truth).
 *
 * Money rule (project-wide): every money field is whole Taka (backend
 * `long`/`bigint`, serialized as a JSON integer). Never use floating-point
 * arithmetic for money. `discountPercent` is a `decimal` percentage
 * (0–100) on the backend, exchanged as a JSON number.
 *
 * Timestamps are ISO instants in UTC (`timestamptz`); display them in
 * Asia/Dhaka via `utils/dhakaTime.ts`.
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
// Branches & courses
// ---------------------------------------------------------------------------

export interface Branch {
  id: string;
  name: string;
  code: string;
  address: string | null;
  isActive: boolean;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface CreateBranchRequest {
  name: string;
  code: string;
  address?: string | null;
}

export interface Course {
  id: string;
  branchId: string;
  name: string;
  code: string;
  description: string | null;
  /** Whole Taka. */
  feeAmount: Taka;
  durationMonths: number | null;
  isActive: boolean;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface CreateCourseRequest {
  branchId: string;
  name: string;
  code: string;
  /** Whole Taka. */
  feeAmount: Taka;
  description?: string | null;
  durationMonths?: number | null;
}

// ---------------------------------------------------------------------------
// Students, admissions & enrollments
// ---------------------------------------------------------------------------

export interface Student {
  id: string;
  branchId: string;
  fullName: string;
  studentCode: string | null;
  phone: string | null;
  email: string | null;
  isActive: boolean;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export type EnrollmentStatus = 'Active' | 'Cancelled';

export interface EnrollmentCourse {
  id: string;
  enrollmentId: string;
  courseId: string;
  /** Fee snapshotted at enrollment time, whole Taka. */
  feeAmount: Taka;
}

export interface Enrollment {
  id: string;
  studentId: string;
  branchId: string;
  status: EnrollmentStatus;
  /** Decimal percentage 0–100 (backend `decimal`). */
  discountPercent: number;
  enrolledAtUtc: string;
  createdAtUtc: string;
  updatedAtUtc: string;
  totalFeeAmount: Taka;
  discountAmount: Taka;
  payableAmount: Taka;
  /** Null on plain enrollment reads; set on student-details reads. */
  netPaidAmount: Taka | null;
  /** Null on plain enrollment reads; negative means the student holds a credit. */
  outstandingAmount: Taka | null;
  courses: EnrollmentCourse[];
}

export interface StudentDetails {
  student: Student;
  enrollments: Enrollment[];
}

export interface CreateAdmissionRequest {
  branchId: string;
  fullName: string;
  courseIds: string[];
  discountPercent: number;
  studentCode?: string | null;
  phone?: string | null;
  email?: string | null;
  /** ISO instant in UTC; omit to use the server clock. */
  enrolledAtUtc?: string;
}

export interface AdmissionResponse {
  student: Student;
  enrollment: Enrollment;
}

export interface CreateEnrollmentRequest {
  studentId: string;
  branchId: string;
  courseIds: string[];
  discountPercent: number;
  enrolledAtUtc?: string;
}

// ---------------------------------------------------------------------------
// Payments & reversals
// ---------------------------------------------------------------------------

export type PaymentMethod = 'Cash' | 'BankTransfer' | 'MobileBanking' | 'Card' | 'Other';

export interface PaymentReversal {
  id: string;
  paymentId: string;
  /** Whole Taka; always equals the original payment amount (full reversal). */
  amount: Taka;
  reason: string;
  reversedBy: string;
  reversedAtUtc: string;
  createdAtUtc: string;
}

export interface Payment {
  id: string;
  branchId: string;
  enrollmentId: string;
  /** Gapless per branch (backend counter table transaction). */
  receiptNumber: number;
  amount: Taka;
  method: PaymentMethod;
  paidAtUtc: string;
  receivedBy: string;
  notes: string | null;
  createdAtUtc: string;
  isReversed: boolean;
  reversal: PaymentReversal | null;
}

export interface CreatePaymentRequest {
  enrollmentId: string;
  branchId: string;
  /** Whole Taka, must be > 0. */
  amount: Taka;
  method: PaymentMethod;
  receivedBy: string;
  notes?: string | null;
  /** ISO instant in UTC; omit to use the server clock. */
  paidAtUtc?: string;
}

export interface CreateReversalRequest {
  reason: string;
  reversedBy: string;
}

// ---------------------------------------------------------------------------
// Daily collection & paging
// ---------------------------------------------------------------------------

export interface DailyCollectionMethodTotal {
  method: string;
  amount: Taka;
  count: number;
}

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
  byMethod: DailyCollectionMethodTotal[];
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
