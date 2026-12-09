/**
 * Service layer — the single integration point between pages and the API.
 * Every function calls the real backend (see `backend/src/Ledger.Api`).
 * Routes and DTO shapes mirror the backend controllers/contracts exactly;
 * there is no mock data anymore.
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
  CreateReversalRequest,
  DailyCollection,
  Enrollment,
  EnrollmentCourse,
  PagedResponse,
  Payment,
  PaymentReversal,
  Student,
  StudentDetails,
} from './types';

export interface PageParams {
  page?: number;
  pageSize?: number;
}

// ---------------------------------------------------------------------------
// Branches
// ---------------------------------------------------------------------------

export async function getBranches(
  params: PageParams & { activeOnly?: boolean } = {},
): Promise<PagedResponse<Branch>> {
  return apiClient.get<PagedResponse<Branch>>(
    withQuery('/branches', {
      activeOnly: params.activeOnly,
      page: params.page,
      pageSize: params.pageSize ?? 100,
    }),
  );
}

export async function createBranch(request: CreateBranchRequest): Promise<Branch> {
  return apiClient.post<Branch>('/branches', request);
}

// ---------------------------------------------------------------------------
// Courses
// ---------------------------------------------------------------------------

export async function getCourses(
  params: PageParams & { branchId?: string; activeOnly?: boolean } = {},
): Promise<PagedResponse<Course>> {
  return apiClient.get<PagedResponse<Course>>(
    withQuery('/courses', {
      branchId: params.branchId,
      activeOnly: params.activeOnly,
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
  params: PageParams & { branchId?: string; search?: string } = {},
): Promise<PagedResponse<Student>> {
  return apiClient.get<PagedResponse<Student>>(
    withQuery('/students', {
      branchId: params.branchId,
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
// Enrollments
// ---------------------------------------------------------------------------

export async function addEnrollmentCourse(
  enrollmentId: string,
  courseId: string,
): Promise<EnrollmentCourse> {
  return apiClient.post<EnrollmentCourse>(`/enrollments/${enrollmentId}/courses`, { courseId });
}

export async function cancelEnrollment(enrollmentId: string): Promise<Enrollment> {
  return apiClient.post<Enrollment>(`/enrollments/${enrollmentId}/cancel`, {});
}

// ---------------------------------------------------------------------------
// Payments & reversals
// ---------------------------------------------------------------------------

export async function createPayment(request: CreatePaymentRequest): Promise<Payment> {
  return apiClient.post<Payment>('/payments', request);
}

export async function listPaymentsByEnrollment(enrollmentId: string): Promise<Payment[]> {
  return apiClient.get<Payment[]>(withQuery('/payments', { enrollmentId }));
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
