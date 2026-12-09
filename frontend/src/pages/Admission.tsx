import { useCallback, useMemo, useState, type FormEvent } from 'react';
import { CircleCheck, Eye, UserPlus, Wallet } from 'lucide-react';
import { Link } from 'react-router-dom';
import { getUserMessage, isApiProblemError, mapServerFieldErrors } from '../api/errorMapping';
import { admitStudent, getCourses } from '../api/services';
import type { AdmissionResponse, Course } from '../api/types';
import { DataTable, type DataTableColumn } from '../components/DataTable';
import { FormField } from '../components/FormField';
import { inputClassName } from '../components/formClasses';
import { PageContainer } from '../components/PageContainer';
import { useBranch } from '../context/BranchContext';
import { useAsyncData } from '../hooks/useAsyncData';
import {
  dhakaDateInputToStartOfDayUtc,
  getTodayDhakaDateInputValue,
  isValidDateInputValue,
} from '../utils/dhakaTime';
import {
  basisPointsToPercentNumber,
  discountTaka,
  formatTaka,
  parsePercentToBasisPoints,
  subtractTaka,
  sumTaka,
} from '../utils/money';

interface AdmissionFormState {
  fullName: string;
  studentCode: string;
  phone: string;
  email: string;
  discountPercent: string;
  admissionDate: string;
}

type AdmissionFormErrors = Partial<Record<keyof AdmissionFormState | 'courseIds' | 'branchId', string>>;

const INITIAL_FORM: AdmissionFormState = {
  fullName: '',
  studentCode: '',
  phone: '',
  email: '',
  discountPercent: '',
  admissionDate: getTodayDhakaDateInputValue(),
};

export function Admission() {
  const { selectedBranch, selectedBranchId } = useBranch();
  const [form, setForm] = useState<AdmissionFormState>(INITIAL_FORM);
  const [errors, setErrors] = useState<AdmissionFormErrors>({});
  const [selectedCourseIds, setSelectedCourseIds] = useState<string[]>([]);
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState<string | null>(null);
  const [created, setCreated] = useState<AdmissionResponse | null>(null);
  const [recentAdmissions, setRecentAdmissions] = useState<AdmissionResponse[]>([]);

  const fetchCourses = useCallback(async (): Promise<Course[]> => {
    if (!selectedBranchId) return [];
    return (await getCourses({ branchId: selectedBranchId, pageSize: 100 })).items;
  }, [selectedBranchId]);

  const { data: coursesData, loading: loadingCourses, error: coursesError, reload: reloadCourses } =
    useAsyncData(fetchCourses);
  const courses = useMemo(() => coursesData ?? [], [coursesData]);

  const updateField = (field: keyof AdmissionFormState, value: string) => {
    setForm((current) => ({ ...current, [field]: value }));
    setErrors((current) => ({ ...current, [field]: undefined }));
  };

  const toggleCourse = (courseId: string, checked: boolean) => {
    setSelectedCourseIds((current) =>
      checked ? [...current, courseId] : current.filter((id) => id !== courseId),
    );
    setErrors((current) => ({ ...current, courseIds: undefined }));
  };

  const selectedCourses = useMemo(
    () => courses.filter((c) => selectedCourseIds.includes(c.id)),
    [courses, selectedCourseIds],
  );

  // Preview only — the authoritative breakdown comes from the server response.
  const discountBasisPoints = useMemo(
    () =>
      form.discountPercent.trim() === ''
        ? 0
        : parsePercentToBasisPoints(form.discountPercent),
    [form.discountPercent],
  );
  const previewSubtotal = useMemo(
    () => sumTaka(selectedCourses.map((c) => c.feeAmount)),
    [selectedCourses],
  );
  const previewDiscount =
    discountBasisPoints === null ? 0 : discountTaka(previewSubtotal, discountBasisPoints);
  const previewPayable = subtractTaka(previewSubtotal, previewDiscount);

  const validate = useCallback((): boolean => {
    const nextErrors: AdmissionFormErrors = {};
    if (form.fullName.trim().length < 3) {
      nextErrors.fullName = 'Enter the student’s full name.';
    }
    if (form.email.trim() !== '' && !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(form.email.trim())) {
      nextErrors.email = 'Enter a valid email address.';
    }
    if (!isValidDateInputValue(form.admissionDate)) {
      nextErrors.admissionDate = 'Choose a valid admission date.';
    } else if (form.admissionDate > getTodayDhakaDateInputValue()) {
      nextErrors.admissionDate = 'Admission date cannot be in the future.';
    }
    if (form.discountPercent.trim() !== '' && discountBasisPoints === null) {
      nextErrors.discountPercent = 'Enter a discount between 0 and 100 (up to 2 decimal places).';
    }
    if (!selectedBranchId) {
      nextErrors.branchId = 'Select a branch first (header).';
    }
    if (selectedCourseIds.length === 0) {
      nextErrors.courseIds = 'Select at least one course.';
    }
    setErrors(nextErrors);
    return Object.keys(nextErrors).length === 0;
  }, [form, discountBasisPoints, selectedBranchId, selectedCourseIds.length]);

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (submitting || !selectedBranchId) return;
    setSubmitError(null);
    setCreated(null);
    if (!validate() || discountBasisPoints === null) return;

    setSubmitting(true);
    try {
      const response = await admitStudent({
        branchId: selectedBranchId,
        fullName: form.fullName.trim(),
        courseIds: selectedCourseIds,
        discountPercent: basisPointsToPercentNumber(discountBasisPoints),
        studentCode: form.studentCode.trim() || null,
        phone: form.phone.trim() || null,
        email: form.email.trim() || null,
        enrolledAtUtc: dhakaDateInputToStartOfDayUtc(form.admissionDate).toISOString(),
      });
      setCreated(response);
      setRecentAdmissions((current) => [response, ...current].slice(0, 5));
      setForm({ ...INITIAL_FORM, admissionDate: getTodayDhakaDateInputValue() });
      setSelectedCourseIds([]);
    } catch (submitFailure) {
      if (isApiProblemError(submitFailure)) {
        setErrors((current) => ({ ...current, ...mapServerFieldErrors(submitFailure) }));
      }
      setSubmitError(getUserMessage(submitFailure));
    } finally {
      setSubmitting(false);
    }
  };

  const recentColumns: DataTableColumn<AdmissionResponse>[] = [
    {
      key: 'student',
      header: 'Student',
      render: (a) => <span className="font-medium text-slate-900">{a.student.fullName}</span>,
    },
    {
      key: 'code',
      header: 'Student Code',
      render: (a) => a.student.studentCode ?? '—',
    },
    {
      key: 'courses',
      header: 'Courses',
      render: (a) => String(a.enrollment.courses.length),
    },
    {
      key: 'payable',
      header: 'Payable (server)',
      align: 'right',
      render: (a) => <span className="font-semibold text-slate-900">{formatTaka(a.enrollment.payableAmount)}</span>,
    },
    {
      key: 'action',
      header: '',
      align: 'right',
      render: (a) => (
        <Link
          to={`/students/${a.student.id}`}
          className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 shadow-sm hover:bg-slate-50"
        >
          <Eye className="h-3.5 w-3.5" aria-hidden="true" />
          View ledger
        </Link>
      ),
    },
  ];

  if (!selectedBranch) return null;

  return (
    <PageContainer
      title="Admission"
      description={`Admit a student to ${selectedBranch.name}. Fees are snapshotted and totals calculated by the server.`}
    >
      {created ? (
        <div role="status" className="rounded-xl border border-emerald-200 bg-emerald-50 px-5 py-4">
          <p className="flex items-center gap-2 font-semibold text-emerald-900">
            <CircleCheck className="h-5 w-5 text-emerald-600" aria-hidden="true" />
            Student admitted successfully
          </p>
          <p className="mt-1 text-sm text-emerald-800">
            {created.student.fullName} · Enrollment{' '}
            <span className="font-medium">{created.enrollment.status}</span> · Total fees{' '}
            {formatTaka(created.enrollment.totalFeeAmount)} · Discount{' '}
            {formatTaka(created.enrollment.discountAmount)} ·{' '}
            <span className="font-semibold">Payable {formatTaka(created.enrollment.payableAmount)}</span>
            {' '}(amounts returned by the server).
          </p>
          <Link
            to={`/students/${created.student.id}`}
            className="mt-3 inline-flex items-center gap-1.5 rounded-lg bg-emerald-600 px-3 py-2 text-sm font-medium text-white hover:bg-emerald-500"
          >
            <Eye className="h-4 w-4" aria-hidden="true" />
            Open student ledger
          </Link>
        </div>
      ) : null}

      <div className="grid items-start gap-6 lg:grid-cols-[minmax(0,1fr)_360px]">
        <form
          onSubmit={(event) => void handleSubmit(event)}
          noValidate
          className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm"
        >
          <h2 className="flex items-center gap-2 text-base font-semibold text-slate-900">
            <UserPlus className="h-5 w-5 text-indigo-600" aria-hidden="true" />
            Student information — {selectedBranch.name}
          </h2>

          {submitError ? (
            <p role="alert" className="mt-4 rounded-lg bg-rose-50 px-3 py-2 text-sm text-rose-700">
              {submitError}
            </p>
          ) : null}
          {errors.branchId ? (
            <p role="alert" className="mt-4 rounded-lg bg-rose-50 px-3 py-2 text-sm text-rose-700">
              {errors.branchId}
            </p>
          ) : null}

          <div className="mt-5 grid gap-4 sm:grid-cols-2">
            <FormField label="Student full name" htmlFor="admission-full-name" required error={errors.fullName}>
              <input
                id="admission-full-name"
                type="text"
                value={form.fullName}
                onChange={(event) => updateField('fullName', event.target.value)}
                placeholder="e.g. Ariful Islam"
                autoComplete="name"
                className={inputClassName(errors.fullName)}
              />
            </FormField>
            <FormField label="Student code (optional)" htmlFor="admission-code" error={errors.studentCode} hint="Unique within this branch">
              <input
                id="admission-code"
                type="text"
                value={form.studentCode}
                onChange={(event) => updateField('studentCode', event.target.value)}
                placeholder="e.g. S-2026-001"
                className={inputClassName(errors.studentCode)}
              />
            </FormField>
            <FormField label="Guardian phone (optional)" htmlFor="admission-phone" error={errors.phone}>
              <input
                id="admission-phone"
                type="tel"
                value={form.phone}
                onChange={(event) => updateField('phone', event.target.value)}
                placeholder="017xxxxxxxx"
                className={inputClassName(errors.phone)}
              />
            </FormField>
            <FormField label="Email (optional)" htmlFor="admission-email" error={errors.email}>
              <input
                id="admission-email"
                type="email"
                value={form.email}
                onChange={(event) => updateField('email', event.target.value)}
                placeholder="guardian@example.com"
                className={inputClassName(errors.email)}
              />
            </FormField>
            <FormField label="Admission date" htmlFor="admission-date" required error={errors.admissionDate} hint="Dhaka business date">
              <input
                id="admission-date"
                type="date"
                value={form.admissionDate}
                max={getTodayDhakaDateInputValue()}
                onChange={(event) => updateField('admissionDate', event.target.value)}
                className={inputClassName(errors.admissionDate)}
              />
            </FormField>
            <FormField
              label="Discount (%)"
              htmlFor="admission-discount"
              error={errors.discountPercent}
              hint="Optional concession, e.g. 10 or 12.5"
            >
              <input
                id="admission-discount"
                type="text"
                inputMode="decimal"
                value={form.discountPercent}
                onChange={(event) => updateField('discountPercent', event.target.value)}
                placeholder="0"
                className={inputClassName(errors.discountPercent)}
              />
            </FormField>
          </div>

          <fieldset className="mt-6">
            <legend className="text-sm font-medium text-slate-700">
              Courses <span className="text-rose-500" aria-hidden="true">*</span>
            </legend>
            <p className="mt-1 text-xs text-slate-500">
              Selected courses are enrolled with their current fees snapshotted by the server.
            </p>
            {loadingCourses ? (
              <div className="mt-3 space-y-2" aria-label="Loading courses">
                <div className="h-9 animate-pulse rounded-lg bg-slate-100" />
                <div className="h-9 animate-pulse rounded-lg bg-slate-100" />
              </div>
            ) : coursesError ? (
              <p role="alert" className="mt-3 text-sm text-rose-600">
                Could not load courses: {coursesError}{' '}
                <button type="button" onClick={reloadCourses} className="font-semibold underline">
                  Retry
                </button>
              </p>
            ) : courses.length === 0 ? (
              <p className="mt-3 text-sm text-slate-500">
                No courses configured for this branch yet — add one on the{' '}
                <Link to="/setup" className="font-medium text-indigo-600 hover:text-indigo-500">
                  Setup page
                </Link>
                .
              </p>
            ) : (
              <div className="mt-3 space-y-2">
                {courses.map((course) => (
                  <label
                    key={course.id}
                    className="flex items-center justify-between gap-3 rounded-lg border border-slate-200 px-3 py-2.5 text-sm hover:bg-slate-50"
                  >
                    <span className="flex items-center gap-2.5">
                      <input
                        type="checkbox"
                        checked={selectedCourseIds.includes(course.id)}
                        onChange={(event) => toggleCourse(course.id, event.target.checked)}
                        className="h-4 w-4 rounded border-slate-300 text-indigo-600 focus:ring-indigo-500"
                      />
                      <span className="font-medium text-slate-800">{course.name}</span>
                      <span className="text-xs text-slate-400">{course.code}</span>
                    </span>
                    <span className="font-medium text-slate-700">{formatTaka(course.feeAmount)}</span>
                  </label>
                ))}
              </div>
            )}
            {errors.courseIds ? (
              <p role="alert" className="mt-2 text-sm text-rose-600">
                {errors.courseIds}
              </p>
            ) : null}
          </fieldset>

          <button
            type="submit"
            disabled={submitting || loadingCourses}
            className="mt-6 inline-flex w-full items-center justify-center gap-2 rounded-lg bg-indigo-600 px-4 py-2.5 text-sm font-semibold text-white shadow-sm hover:bg-indigo-500 disabled:cursor-not-allowed disabled:opacity-60 sm:w-auto"
          >
            <UserPlus className="h-4 w-4" aria-hidden="true" />
            {submitting ? 'Admitting student…' : 'Admit student'}
          </button>
        </form>

        {/* Preview summary — authoritative totals are returned by the server. */}
        <aside className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm lg:sticky lg:top-24">
          <h2 className="flex items-center gap-2 text-base font-semibold text-slate-900">
            <Wallet className="h-5 w-5 text-indigo-600" aria-hidden="true" />
            Fee preview
          </h2>
          {selectedCourses.length === 0 ? (
            <p className="mt-3 text-sm text-slate-500">Select at least one course.</p>
          ) : (
            <dl className="mt-4 space-y-2 text-sm">
              {selectedCourses.map((course) => (
                <div key={course.id} className="flex items-center justify-between">
                  <dt className="text-slate-600">{course.name}</dt>
                  <dd className="font-medium text-slate-800">{formatTaka(course.feeAmount)}</dd>
                </div>
              ))}
              <div className="flex items-center justify-between border-t border-slate-100 pt-2">
                <dt className="text-slate-600">Subtotal</dt>
                <dd className="font-medium text-slate-800">{formatTaka(previewSubtotal)}</dd>
              </div>
              {discountBasisPoints !== null && discountBasisPoints > 0 ? (
                <div className="flex items-center justify-between text-amber-700">
                  <dt>Estimated discount</dt>
                  <dd className="font-medium">−{formatTaka(previewDiscount)}</dd>
                </div>
              ) : null}
              <div className="flex items-center justify-between border-t border-slate-200 pt-3">
                <dt className="font-semibold text-slate-900">Estimated payable</dt>
                <dd className="text-lg font-bold text-slate-900">{formatTaka(previewPayable)}</dd>
              </div>
            </dl>
          )}
          <p className="mt-4 text-xs leading-relaxed text-slate-500">
            Preview only. The server snapshots course fees at enrollment and
            returns the authoritative totals, which are shown after submission.
          </p>
        </aside>
      </div>

      {recentAdmissions.length > 0 ? (
        <section aria-labelledby="recent-admissions">
          <h2 id="recent-admissions" className="mb-3 text-base font-semibold text-slate-900">
            Recently admitted (this session)
          </h2>
          <DataTable columns={recentColumns} rows={recentAdmissions} rowKey={(a) => a.student.id} />
        </section>
      ) : null}
    </PageContainer>
  );
}
