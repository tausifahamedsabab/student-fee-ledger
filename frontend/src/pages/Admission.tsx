import { useCallback, useMemo, useState, type FormEvent } from 'react';
import { CircleCheck, Eye, UserPlus, Wallet } from 'lucide-react';
import { Link } from 'react-router-dom';
import { getUserMessage, isApiProblemError, mapServerFieldErrors } from '../api/errorMapping';
import { admitStudent, getCourses, getPrograms } from '../api/services';
import type { AdmissionResponse, Course, Program } from '../api/types';
import { DataTable, type DataTableColumn } from '../components/DataTable';
import { FormField } from '../components/FormField';
import { inputClassName } from '../components/formClasses';
import { PageContainer } from '../components/PageContainer';
import { NoBranchEmptyState } from '../components/StateViews';
import { useBranch } from '../context/BranchContext';
import { useAsyncData } from '../hooks/useAsyncData';
import {
  basisPointsToPercentNumber,
  discountTaka,
  formatTaka,
  parsePercentToBasisPoints,
  subtractTaka,
} from '../utils/money';

interface AdmissionFormState {
  name: string;
  mobile: string;
  discountPercent: string;
}

type AdmissionFormErrors = Partial<Record<keyof AdmissionFormState | 'courseIds' | 'programId', string>>;

const INITIAL_FORM: AdmissionFormState = { name: '', mobile: '', discountPercent: '' };

const EMPTY_COURSES: Course[] = [];

export function Admission() {
  const { selectedBranch, selectedBranchId } = useBranch();
  const [form, setForm] = useState<AdmissionFormState>(INITIAL_FORM);
  const [errors, setErrors] = useState<AdmissionFormErrors>({});
  const [programId, setProgramId] = useState('');
  const [selectedCourseIds, setSelectedCourseIds] = useState<string[]>([]);
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState<string | null>(null);
  const [created, setCreated] = useState<AdmissionResponse | null>(null);
  const [recentAdmissions, setRecentAdmissions] = useState<AdmissionResponse[]>([]);

  const fetchPrograms = useCallback(async (): Promise<Program[]> => {
    return (await getPrograms({ pageSize: 100 })).items;
  }, []);
  const { data: programsData, loading: loadingPrograms, error: programsError, reload: reloadPrograms } =
    useAsyncData(fetchPrograms);
  const programs = programsData ?? [];
  const effectiveProgramId = programId || programs[0]?.id || '';

  const fetchCourses = useCallback(async (): Promise<Course[]> => {
    if (!effectiveProgramId) return [];
    return (await getCourses({ programId: effectiveProgramId, pageSize: 100 })).items;
  }, [effectiveProgramId]);
  const { data: coursesData, loading: loadingCourses, error: coursesError, reload: reloadCourses } =
    useAsyncData(fetchCourses);
  const courses = coursesData ?? EMPTY_COURSES;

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

  // Preview only (per-line, integer basis points) — the server snapshots and
  // returns the authoritative per-course discount/payable and totals.
  const discountBasisPoints = useMemo(
    () => (form.discountPercent.trim() === '' ? 0 : parsePercentToBasisPoints(form.discountPercent)),
    [form.discountPercent],
  );
  const previewLines = useMemo(
    () =>
      selectedCourses.map((course) => {
        const discount = discountBasisPoints === null ? 0 : discountTaka(course.feeAmount, discountBasisPoints);
        return { course, discount, payable: subtractTaka(course.feeAmount, discount) };
      }),
    [selectedCourses, discountBasisPoints],
  );
  const previewTotalFee = previewLines.reduce((sum, line) => sum + line.course.feeAmount, 0);
  const previewTotalDiscount = previewLines.reduce((sum, line) => sum + line.discount, 0);
  const previewTotalPayable = previewLines.reduce((sum, line) => sum + line.payable, 0);

  const validate = useCallback((): boolean => {
    const nextErrors: AdmissionFormErrors = {};
    if (form.name.trim().length < 3) nextErrors.name = 'Enter the student’s full name.';
    if (!form.mobile.trim()) nextErrors.mobile = 'Mobile number is required.';
    if (!effectiveProgramId) nextErrors.programId = 'Select a program.';
    if (form.discountPercent.trim() !== '' && discountBasisPoints === null) {
      nextErrors.discountPercent = 'Enter a discount between 0 and 100 (up to 2 decimal places).';
    }
    if (selectedCourseIds.length === 0) nextErrors.courseIds = 'Select at least one course.';
    setErrors(nextErrors);
    return Object.keys(nextErrors).length === 0;
  }, [form, discountBasisPoints, effectiveProgramId, selectedCourseIds.length]);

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
        programId: effectiveProgramId,
        name: form.name.trim(),
        mobile: form.mobile.trim(),
        courseIds: selectedCourseIds,
        discountPercent: basisPointsToPercentNumber(discountBasisPoints),
      });
      setCreated(response);
      setRecentAdmissions((current) => [response, ...current].slice(0, 5));
      setForm(INITIAL_FORM);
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
      render: (a) => <span className="font-medium text-slate-900">{a.student.name}</span>,
    },
    {
      key: 'mobile',
      header: 'Mobile',
      render: (a) => a.student.mobile,
    },
    {
      key: 'courses',
      header: 'Courses',
      render: (a) => String(a.courses.length),
    },
    {
      key: 'payable',
      header: 'Payable (server)',
      align: 'right',
      render: (a) => <span className="font-semibold text-slate-900">{formatTaka(a.student.totalPayable)}</span>,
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

  if (!selectedBranch) {
    return (
      <PageContainer title="Admission" description="Admit a new student.">
        <NoBranchEmptyState />
      </PageContainer>
    );
  }

  const busy = submitting || loadingPrograms || loadingCourses;

  return (
    <PageContainer
      title="Admission"
      description={`Admit a student to ${selectedBranch.name}. The server snapshots course fees and returns the authoritative totals.`}
    >
      {created ? (
        <div role="status" className="rounded-xl border border-emerald-200 bg-emerald-50 px-5 py-4">
          <p className="flex items-center gap-2 font-semibold text-emerald-900">
            <CircleCheck className="h-5 w-5 text-emerald-600" aria-hidden="true" />
            Student admitted successfully
          </p>
          <p className="mt-1 text-sm text-emerald-800">
            {created.student.name} ({created.student.mobile}) · Total fees{' '}
            {formatTaka(created.student.totalFee)} · Discount {formatTaka(created.student.totalDiscount)} ·{' '}
            <span className="font-semibold">Payable {formatTaka(created.student.totalPayable)}</span>{' '}
            (amounts returned by the server).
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

          <div className="mt-5 grid gap-4 sm:grid-cols-2">
            <FormField label="Student full name" htmlFor="admission-name" required error={errors.name}>
              <input
                id="admission-name"
                type="text"
                value={form.name}
                onChange={(event) => updateField('name', event.target.value)}
                placeholder="e.g. Ariful Islam"
                autoComplete="name"
                className={inputClassName(errors.name)}
              />
            </FormField>
            <FormField label="Mobile number" htmlFor="admission-mobile" required error={errors.mobile}>
              <input
                id="admission-mobile"
                type="tel"
                value={form.mobile}
                onChange={(event) => updateField('mobile', event.target.value)}
                placeholder="017xxxxxxxx"
                className={inputClassName(errors.mobile)}
              />
            </FormField>
            <FormField label="Program" htmlFor="admission-program" required error={errors.programId}>
              <select
                id="admission-program"
                value={effectiveProgramId}
                disabled={loadingPrograms || programs.length === 0}
                onChange={(event) => {
                  setProgramId(event.target.value);
                  setSelectedCourseIds([]);
                  setErrors((current) => ({ ...current, programId: undefined, courseIds: undefined }));
                }}
                className={inputClassName(errors.programId)}
              >
                {loadingPrograms ? (
                  <option value="">Loading programs…</option>
                ) : programs.length === 0 ? (
                  <option value="">No programs configured</option>
                ) : (
                  programs.map((program) => (
                    <option key={program.id} value={program.id}>
                      {program.name}
                    </option>
                  ))
                )}
              </select>
              {programsError ? (
                <span className="mt-1 block text-xs text-rose-600">
                  Could not load programs: {programsError}{' '}
                  <button type="button" onClick={reloadPrograms} className="font-semibold underline">
                    Retry
                  </button>
                </span>
              ) : programs.length === 0 && !loadingPrograms ? (
                <span className="mt-1 block text-xs text-slate-500">
                  Create a program on the{' '}
                  <Link to="/setup" className="font-medium text-indigo-600">Setup page</Link> first.
                </span>
              ) : null}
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
              Selected courses are snapshotted (name + fee) by the server at admission.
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
                No courses in this program yet — add one on the{' '}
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
            disabled={busy}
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
          {previewLines.length === 0 ? (
            <p className="mt-3 text-sm text-slate-500">Select at least one course.</p>
          ) : (
            <dl className="mt-4 space-y-2 text-sm">
              {previewLines.map((line) => (
                <div key={line.course.id} className="flex items-center justify-between">
                  <dt className="text-slate-600">
                    {line.course.name}
                    {line.discount > 0 ? (
                      <span className="block text-xs text-amber-700">discount −{formatTaka(line.discount)}</span>
                    ) : null}
                  </dt>
                  <dd className="font-medium text-slate-800">{formatTaka(line.payable)}</dd>
                </div>
              ))}
              <div className="flex items-center justify-between border-t border-slate-200 pt-3">
                <dt className="font-semibold text-slate-900">Estimated payable</dt>
                <dd className="text-lg font-bold text-slate-900">{formatTaka(previewTotalPayable)}</dd>
              </div>
              <p className="text-xs text-slate-500">
                Fees {formatTaka(previewTotalFee)} · discount {formatTaka(previewTotalDiscount)} (preview)
              </p>
            </dl>
          )}
          <p className="mt-4 text-xs leading-relaxed text-slate-500">
            Preview only. The server snapshots each course’s fee/discount/payable at
            admission and returns the authoritative totals, shown after submission.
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
