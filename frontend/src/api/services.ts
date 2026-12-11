/**
 * Service layer — the single integration point between pages and the API.
 * Every function calls the real backend (see `backend/src/Ledger.Api`).
 * Routes and DTO shapes mirror the backend controllers/contracts exactly.
 *
 * Money fields are whole-Taka integers end-to-end. Timestamps are UTC
 * instants; business dates (daily collection) are Asia/Dhaka dates sent
 * to the backend, which converts them to the UTC range.
 */

import { apiClient, withQuery } from './client';
import type {
  AdmissionResponse,
  Branch,
  BranchDueReport,
  Course,
  CreateAdmissionRequest,
  CreateBranchRequest,
  CreateCourseRequest,
  CreatePaymentRequest,
  CreateProgramRequest,
  CreateReversalRequest,
  DailyCollection,
  PagedResponse,
  Payment,
  PaymentReversal,
  Program,
  StudentDetails,
  StudentListItem,
} from './types';

export interface PageParams {
  page?: number;
  pageSize?: number;
}

// ---------------------------------------------------------------------------
// Branches & programs
// ---------------------------------------------------------------------------

export async function getBranches(params: PageParams = {}): Promise<PagedResponse<Branch>> {
  // The branch selector needs every branch: page through the API
  // (server clamps pageSize to 100) instead of silently truncating.
  const pageSize = params.pageSize ?? 100;
  const first = await apiClient.get<PagedResponse<Branch>>(
    withQuery('/branches', { page: params.page ?? 1, pageSize }),
  );
  if (params.page !== undefined || first.totalPages <= 1) {
    return first;
  }
  const items = [...first.items];
  for (let page = 2; page <= first.totalPages; page++) {
    const next = await apiClient.get<PagedResponse<Branch>>(
      withQuery('/branches', { page, pageSize }),
    );
    items.push(...next.items);
  }
  return { ...first, items };
}

export async function createBranch(request: CreateBranchRequest): Promise<Branch> {
  return apiClient.post<Branch>('/branches', request);
}

export async function getPrograms(
  params: PageParams & { isActive?: boolean } = {},
): Promise<PagedResponse<Program>> {
  return apiClient.get<PagedResponse<Program>>(
    withQuery('/programs', {
      page: params.page,
      pageSize: params.pageSize ?? 100,
      isActive: params.isActive,
    }),
  );
}

export async function createProgram(request: CreateProgramRequest): Promise<Program> {
  return apiClient.post<Program>('/programs', request);
}

/** Soft-archives (false) or restores (true) a program; nothing is deleted. */
export async function setProgramActive(programId: string, isActive: boolean): Promise<Program> {
  return apiClient.patch<Program>(`/programs/${programId}`, { isActive });
}

// ---------------------------------------------------------------------------
// Courses
// ---------------------------------------------------------------------------

export async function getCourses(
  params: PageParams & { programId?: string } = {},
): Promise<PagedResponse<Course>> {
  return apiClient.get<PagedResponse<Course>>(
    withQuery('/courses', {
      programId: params.programId,
      page: params.page,
      pageSize: params.pageSize ?? 100,
    }),
  );
}

export async function createCourse(request: CreateCourseRequest): Promise<Course> {
  return apiClient.post<Course>('/courses', request);
}

/** Updates only the course's current fee; admission snapshots are untouched. */
export async function updateCourseFee(courseId: string, fee: number): Promise<Course> {
  return apiClient.patch<Course>(`/courses/${courseId}`, { fee });
}

// ---------------------------------------------------------------------------
// Students & admissions
// ---------------------------------------------------------------------------

export async function searchStudents(
  params: PageParams & { branchId?: string; programId?: string; search?: string } = {},
): Promise<PagedResponse<StudentListItem>> {
  return apiClient.get<PagedResponse<StudentListItem>>(
    withQuery('/students', {
      branchId: params.branchId,
      programId: params.programId,
      search: params.search?.trim() || undefined,
      page: params.page ?? 1,
      pageSize: params.pageSize ?? 20,
    }),
  );
}

export async function getStudentDetails(id: string): Promise<StudentDetails> {
  return apiClient.get<StudentDetails>(`/students/${id}`);
}

export async function admitStudent(request: CreateAdmissionRequest): Promise<AdmissionResponse> {
  // Canonical B4 route (POST /api/admissions is a backward-compatible alias).
  return apiClient.post<AdmissionResponse>('/students', request);
}

// ---------------------------------------------------------------------------
// Payments & reversals
// ---------------------------------------------------------------------------

export async function createPayment(request: CreatePaymentRequest): Promise<Payment> {
  // The idempotency key travels in both the body (backend contract) and the
  // Idempotency-Key header; callers keep the same key across retries.
  return apiClient.post<Payment>('/payments', request, {
    headers: { 'Idempotency-Key': request.idempotencyKey },
  });
}

export async function listPaymentsByStudent(studentId: string): Promise<Payment[]> {
  return apiClient.get<Payment[]>(withQuery('/payments', { studentId }));
}

export async function reversePayment(
  paymentId: string,
  request: CreateReversalRequest,
): Promise<PaymentReversal> {
  // Canonical singular route (B7); the UUID Idempotency-Key header takes
  // precedence over the body field, which is sent as a compatible fallback.
  return apiClient.post<PaymentReversal>(`/payments/${paymentId}/reversal`, request, {
    headers: { 'Idempotency-Key': request.idempotencyKey },
  });
}

// ---------------------------------------------------------------------------
// Daily collection
// ---------------------------------------------------------------------------

/** Outstanding dues for a branch, aggregated by program (server-side SQL). */
export async function getBranchDues(branchId: string): Promise<BranchDueReport> {
  return apiClient.get<BranchDueReport>(`/branches/${branchId}/dues`);
}

/** `dateInput` is a Dhaka business date (YYYY-MM-DD). Canonical B8 route. */
export async function getDailyCollection(branchId: string, dateInput: string): Promise<DailyCollection> {
  return apiClient.get<DailyCollection>(
    withQuery(`/branches/${branchId}/collections`, { date: dateInput }),
  );
}
