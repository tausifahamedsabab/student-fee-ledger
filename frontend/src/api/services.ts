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
  Student,
  StudentDetails,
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

export async function getPrograms(params: PageParams = {}): Promise<PagedResponse<Program>> {
  return apiClient.get<PagedResponse<Program>>(
    withQuery('/programs', { page: params.page, pageSize: params.pageSize ?? 100 }),
  );
}

export async function createProgram(request: CreateProgramRequest): Promise<Program> {
  return apiClient.post<Program>('/programs', request);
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

// ---------------------------------------------------------------------------
// Students & admissions
// ---------------------------------------------------------------------------

export async function searchStudents(
  params: PageParams & { branchId?: string; programId?: string; search?: string } = {},
): Promise<PagedResponse<Student>> {
  return apiClient.get<PagedResponse<Student>>(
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
  return apiClient.post<AdmissionResponse>('/admissions', request);
}

// ---------------------------------------------------------------------------
// Payments & reversals
// ---------------------------------------------------------------------------

export async function createPayment(request: CreatePaymentRequest): Promise<Payment> {
  return apiClient.post<Payment>('/payments', request);
}

export async function listPaymentsByStudent(studentId: string): Promise<Payment[]> {
  return apiClient.get<Payment[]>(withQuery('/payments', { studentId }));
}

export async function reversePayment(
  paymentId: string,
  request: CreateReversalRequest,
): Promise<PaymentReversal> {
  return apiClient.post<PaymentReversal>(`/payments/${paymentId}/reversals`, request);
}

// ---------------------------------------------------------------------------
// Daily collection
// ---------------------------------------------------------------------------

/** `dateInput` is a Dhaka business date (YYYY-MM-DD). */
export async function getDailyCollection(branchId: string, dateInput: string): Promise<DailyCollection> {
  return apiClient.get<DailyCollection>(
    withQuery('/reports/daily-collection', { branchId, date: dateInput }),
  );
}
