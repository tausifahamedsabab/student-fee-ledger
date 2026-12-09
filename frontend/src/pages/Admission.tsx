import { useCallback, useMemo, useState, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { getUserMessage, isApiProblemError, mapServerFieldErrors } from '../api/errorMapping';
import { admitStudent, getCourses, getPrograms } from '../api/services';
import type { AdmissionResponse, Course, Program } from '../api/types';
import { DataTable, type DataTableColumn } from '../components/DataTable';
import { FormField } from '../components/FormField';
import { MSIcon } from '../components/MSIcon';
import { PageContainer } from '../components/PageContainer';
import { NoBranchEmptyState } from '../components/StateViews';
import { useToast } from '../components/Toast';
import {
  inputClassName,
  PRIMARY_BUTTON_CLASSES,
  SECONDARY_BUTTON_CLASSES,
} from '../components/formClasses';
import { useBranch } from '../context/BranchContext';
import { useAsyncData } from '../hooks/useAsyncData';
import { formatDhaka } from '../utils/dhakaTime';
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

/** Bangladeshi mobile format enforced by the backend (B4). */
const BD_MOBILE_PATTERN = /^01[3-9]\d{8}$/;

export function Admission() {
  const { branches, selectedBranch, selectedBranchId, selectBranch } = useBranch();
  const toast = useToast();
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
  const discountInvalid = form.discountPercent.trim() !== '' && discountBasisPoints === null;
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
    if (!form.mobile.trim()) {
      nextErrors.mobile = 'Mobile number is required.';
    } else if (!BD_MOBILE_PATTERN.test(form.mobile.trim())) {
      nextErrors.mobile = 'Enter a valid Bangladeshi mobile number (e.g. 01712345678).';
    }
    if (!effectiveProgramId) nextErrors.programId = 'Select a program.';
    if (form.discountPercent.trim() !== '' && discountBasisPoints === null) {
      nextErrors.discountPercent = 'Discount must be between 0 and 100 (up to 2 decimal places).';
    }
    if (selectedCourseIds.length === 0) nextErrors.courseIds = 'Select at least one course.';
    setErrors(nextErrors);
    return Object.keys(nextErrors).length === 0;
  }, [form, discountBasisPoints, effectiveProgramId, selectedCourseIds.length]);

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (submitting || !selectedBranchId) return;
    setSubmitError(null);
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
      toast.success(`Student admitted successfully — payable ${formatTaka(response.student.totalPayable)}.`);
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
      render: (a) => <span className="font-title text-title-sm text-on-surface">{a.student.name}</span>,
    },
    {
      key: 'mobile',
      header: 'Mobile',
      render: (a) => <span className="font-mono text-mono-sm tabular-nums">{a.student.mobile}</span>,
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
      render: (a) => (
        <span className="font-mono text-mono-md font-semibold tabular-nums text-on-surface">
          {formatTaka(a.student.totalPayable)}
        </span>
      ),
    },
    {
      key: 'action',
      header: '',
      align: 'right',
      render: (a) => (
        <Link
          to={`/students/${a.student.id}`}
          className="inline-flex min-h-[36px] items-center gap-1.5 rounded-lg border border-outline-variant bg-surface-container-lowest px-3 py-1.5 font-label text-label-md text-on-surface hover:bg-surface-container-low"
        >
          <MSIcon name="visibility" className="text-[18px]" />
          View ledger
        </Link>
      ),
    },
  ];

  if (!selectedBranch) {
    return (
      <PageContainer title="New Admission" description="Enroll a student into a program, select their courses, and calculate payable fees.">
        <NoBranchEmptyState />
      </PageContainer>
    );
  }

  const busy = submitting || loadingPrograms || loadingCourses;

  return (
    <PageContainer
      title="New Admission"
      description="Enroll a student into a program, select their courses, and calculate payable fees."
    >
      {created ? (
        <div className="flex max-w-3xl flex-col gap-6">
          <div
            role="status"
            className="flex items-center gap-3 rounded-xl border border-success/30 bg-success-container px-6 py-4 text-on-success-container"
          >
            <MSIcon name="check_circle" className="shrink-0 text-[24px] text-success" />
            <div className="flex flex-col">
              <span className="font-headline text-title-md">Student admitted successfully</span>
              <span className="font-body text-body-sm">
                {created.student.name} · {created.student.mobile} · Admitted at {created.branch.name} ({created.branch.code}) ·{' '}
                {formatDhaka(created.student.createdAtUtc)}
              </span>
              <span className="font-body text-body-sm">
                Total fees {formatTaka(created.student.totalFee)} · Discount {formatTaka(created.student.totalDiscount)} · Payable{' '}
                {formatTaka(created.initialDueAmount)} (amounts returned by the server).
              </span>
            </div>
          </div>

          <section className="rounded-xl border border-outline-variant bg-surface-container-lowest p-6">
            <h2 className="font-headline text-title-lg text-on-surface">Saved Fee Summary</h2>
            <div className="mt-4 w-full overflow-x-auto rounded-lg border border-outline-variant">
              <table className="w-full border-collapse text-left">
                <thead className="border-b border-outline-variant bg-surface-container-low">
                  <tr>
                    <th className="px-3 py-2 font-label text-label-sm text-on-surface-variant">Course</th>
                    <th className="px-3 py-2 text-right font-label text-label-sm text-on-surface-variant">Fee</th>
                    <th className="px-3 py-2 text-right font-label text-label-sm text-on-surface-variant">Discount</th>
                    <th className="px-3 py-2 text-right font-label text-label-sm text-on-surface-variant">Payable</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-outline-variant/60">
                  {created.courses.map((course) => (
                    <tr key={course.id}>
                      <td className="px-3 py-2 font-body text-body-md text-on-surface">{course.courseName}</td>
                      <td className="px-3 py-2 text-right font-mono text-mono-sm tabular-nums">{formatTaka(course.feeAmount)}</td>
                      <td className="px-3 py-2 text-right font-mono text-mono-sm tabular-nums text-on-surface-variant">
                        {course.discountAmount > 0 ? `−${formatTaka(course.discountAmount)}` : formatTaka(0)}
                      </td>
                      <td className="px-3 py-2 text-right font-mono text-mono-sm tabular-nums text-on-surface">
                        {formatTaka(course.payableAmount)}
                      </td>
                    </tr>
                  ))}
                </tbody>
                <tfoot className="border-t border-outline-variant bg-surface-container-low">
                  <tr>
                    <td className="px-3 py-2 font-title text-title-sm text-on-surface">Total</td>
                    <td className="px-3 py-2 text-right font-mono text-mono-md tabular-nums">{formatTaka(created.student.totalFee)}</td>
                    <td className="px-3 py-2 text-right font-mono text-mono-md tabular-nums">
                      {created.student.totalDiscount > 0 ? `−${formatTaka(created.student.totalDiscount)}` : formatTaka(0)}
                    </td>
                    <td className="px-3 py-2 text-right font-mono text-mono-md tabular-nums text-on-surface">
                      {formatTaka(created.student.totalPayable)}
                    </td>
                  </tr>
                </tfoot>
              </table>
            </div>
            <div className="flex flex-wrap items-center justify-end gap-2 pt-4">
              <button
                type="button"
                onClick={() => setCreated(null)}
                className={SECONDARY_BUTTON_CLASSES}
              >
                Admit another student
              </button>
              <Link to={`/students/${created.student.id}`} className={PRIMARY_BUTTON_CLASSES}>
                Open student ledger
                <MSIcon name="arrow_forward" className="text-[18px]" />
              </Link>
            </div>
          </section>
        </div>
      ) : (
        <div className="grid items-start gap-6 lg:grid-cols-12">
          <section className="rounded-xl border border-outline-variant bg-surface-container-lowest p-6 lg:col-span-7">
            <div className="flex items-center justify-between gap-4 border-b border-outline-variant/60 pb-4">
              <h2 className="font-headline text-title-lg text-on-surface">Student Admission</h2>
              <span className="font-label text-label-sm text-on-surface-variant">All fields required unless noted</span>
            </div>

            <form onSubmit={(event) => void handleSubmit(event)} noValidate className="mt-4 flex flex-col gap-4">
              {submitError ? (
                <p role="alert" className="rounded-lg bg-error-container/40 px-3 py-2 font-body text-body-md text-on-error-container">
                  {submitError}
                </p>
              ) : null}

              <div className="grid gap-4 md:grid-cols-2">
                <FormField label="Student full name" htmlFor="admission-name" required error={errors.name}>
                  <input
                    id="admission-name"
                    type="text"
                    value={form.name}
                    onChange={(event) => updateField('name', event.target.value)}
                    placeholder="Enter student's full name"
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
                    placeholder="01XXXXXXXXX"
                    className={`${inputClassName(errors.mobile)} font-mono tabular-nums`}
                  />
                </FormField>
              </div>

              <div className="grid gap-4 md:grid-cols-2">
                <FormField label="Branch" htmlFor="admission-branch" required>
                  <select
                    id="admission-branch"
                    value={selectedBranchId ?? ''}
                    disabled={branches.length === 0}
                    onChange={(event) => selectBranch(event.target.value)}
                    className={inputClassName()}
                  >
                    {branches.map((branch) => (
                      <option key={branch.id} value={branch.id}>
                        {branch.name} ({branch.code})
                      </option>
                    ))}
                  </select>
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
                    <span className="mt-1 block font-body text-body-sm text-error">
                      Could not load programs: {programsError}{' '}
                      <button type="button" onClick={reloadPrograms} className="font-semibold underline">
                        Retry
                      </button>
                    </span>
                  ) : programs.length === 0 && !loadingPrograms ? (
                    <span className="mt-1 block font-body text-body-sm text-on-surface-variant">
                      Create a program on the{' '}
                      <Link to="/setup" className="font-medium text-primary">Setup page</Link> first.
                    </span>
                  ) : null}
                </FormField>
              </div>

              <fieldset>
                <div className="flex items-center justify-between">
                  <legend className="float-left font-label text-label-md text-on-surface">
                    Select courses <span className="text-error" aria-hidden="true">*</span>
                  </legend>
                  <span className="font-body text-body-sm text-on-surface-variant">
                    {selectedCourseIds.length} selected
                  </span>
                </div>
                <p className="mt-1 clear-left font-body text-body-sm text-on-surface-variant">
                  Selected courses are snapshotted (name + fee) by the server at admission.
                </p>
                {loadingCourses ? (
                  <div className="mt-3 space-y-2" aria-label="Loading courses">
                    <div className="h-9 animate-pulse rounded-lg bg-surface-container" />
                    <div className="h-9 animate-pulse rounded-lg bg-surface-container" />
                  </div>
                ) : coursesError ? (
                  <p role="alert" className="mt-3 font-body text-body-md text-error">
                    Could not load courses: {coursesError}{' '}
                    <button type="button" onClick={reloadCourses} className="font-semibold underline">
                      Retry
                    </button>
                  </p>
                ) : courses.length === 0 ? (
                  <p className="mt-3 font-body text-body-md text-on-surface-variant">
                    No courses in this program yet — add one on the{' '}
                    <Link to="/setup" className="font-medium text-primary hover:underline">
                      Setup page
                    </Link>
                    .
                  </p>
                ) : (
                  <div className="mt-3 flex flex-col divide-y divide-outline-variant/60 overflow-hidden rounded-lg border border-outline-variant bg-surface-container-lowest">
                    {courses.map((course) => (
                      <label
                        key={course.id}
                        className="flex cursor-pointer items-center justify-between gap-4 px-4 py-2 transition-colors duration-100 hover:bg-surface-container-low/60"
                      >
                        <span className="flex items-center gap-2">
                          <input
                            type="checkbox"
                            checked={selectedCourseIds.includes(course.id)}
                            onChange={(event) => toggleCourse(course.id, event.target.checked)}
                            className="h-4 w-4 rounded border-outline-variant text-primary accent-[#005C55] focus:ring-primary"
                          />
                          <span className="font-body text-body-md text-on-surface">{course.name}</span>
                        </span>
                        <span className="font-mono text-mono-md tabular-nums text-on-surface">{formatTaka(course.feeAmount)}</span>
                      </label>
                    ))}
                  </div>
                )}
                {errors.courseIds ? (
                  <p role="alert" className="mt-2 font-body text-body-sm text-error">
                    {errors.courseIds}
                  </p>
                ) : null}
              </fieldset>

              <div className="max-w-[240px]">
                <FormField
                  label="Discount (%)"
                  htmlFor="admission-discount"
                  error={errors.discountPercent}
                  hint="Optional concession, e.g. 15 for previous batch students"
                >
                  <input
                    id="admission-discount"
                    type="text"
                    inputMode="decimal"
                    value={form.discountPercent}
                    onChange={(event) => updateField('discountPercent', event.target.value)}
                    placeholder="0"
                    className={`${inputClassName(errors.discountPercent)} text-right font-mono tabular-nums`}
                  />
                </FormField>
              </div>

              <div className="flex flex-wrap items-center justify-between gap-4 border-t border-outline-variant/60 pt-4">
                <span className="inline-flex items-center gap-1 font-body text-body-sm text-on-surface-variant">
                  <MSIcon name="storefront" className="text-[18px] text-primary" />
                  Admitted at: {selectedBranch.name} ({selectedBranch.code})
                </span>
                <button type="submit" disabled={busy} className={PRIMARY_BUTTON_CLASSES}>
                  <MSIcon name="person_add" className="text-[18px]" />
                  {submitting ? 'Admitting student…' : 'Admit student'}
                </button>
              </div>
            </form>
          </section>

          {/* Fee summary preview — authoritative totals are returned by the server. */}
          <aside className="rounded-xl border border-outline-variant bg-surface-container-lowest p-6 lg:sticky lg:top-24 lg:col-span-5">
            <div className="flex items-center justify-between gap-2 border-b border-outline-variant/60 pb-4">
              <h2 className="font-headline text-title-lg text-on-surface">Fee Summary</h2>
              {discountInvalid ? (
                <span className="rounded-full bg-warning-container px-2 py-1 font-label text-label-sm text-on-warning-container">
                  Invalid discount %
                </span>
              ) : discountBasisPoints !== null && discountBasisPoints > 0 ? (
                <span className="rounded-full bg-warning-container px-2 py-1 font-label text-label-sm text-on-warning-container">
                  Discount applied
                </span>
              ) : null}
            </div>
            {previewLines.length === 0 ? (
              <p className="mt-3 font-body text-body-md text-on-surface-variant">Select at least one course.</p>
            ) : (
              <>
                <div className="mt-4 w-full overflow-x-auto rounded-lg border border-outline-variant">
                  <table className="w-full border-collapse text-left">
                    <thead className="border-b border-outline-variant bg-surface-container-low">
                      <tr>
                        <th className="px-3 py-2 font-label text-label-sm text-on-surface-variant">Course</th>
                        <th className="px-3 py-2 text-right font-label text-label-sm text-on-surface-variant">Fee</th>
                        <th className="px-3 py-2 text-right font-label text-label-sm text-on-surface-variant">Discount</th>
                        <th className="px-3 py-2 text-right font-label text-label-sm text-on-surface-variant">Payable</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-outline-variant/60">
                      {previewLines.map((line) => (
                        <tr key={line.course.id}>
                          <td className="px-3 py-2 font-body text-body-sm text-on-surface">{line.course.name}</td>
                          <td className="px-3 py-2 text-right font-mono text-mono-sm tabular-nums">{formatTaka(line.course.feeAmount)}</td>
                          <td className="px-3 py-2 text-right font-mono text-mono-sm tabular-nums text-on-surface-variant">
                            {line.discount > 0 ? `−${formatTaka(line.discount)}` : formatTaka(0)}
                          </td>
                          <td className="px-3 py-2 text-right font-mono text-mono-sm tabular-nums text-on-surface">
                            {formatTaka(line.payable)}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
                <div className="mt-4 flex flex-col gap-2 rounded-lg border border-outline-variant/60 bg-surface-container-low p-4">
                  <div className="flex items-center justify-between">
                    <span className="font-body text-body-md text-on-surface-variant">Total Fee</span>
                    <span className="font-mono text-mono-md tabular-nums text-on-surface">{formatTaka(previewTotalFee)}</span>
                  </div>
                  <div className="flex items-center justify-between">
                    <span className="font-body text-body-md text-on-surface-variant">Total Discount</span>
                    <span className="font-mono text-mono-md tabular-nums text-on-surface-variant">{formatTaka(previewTotalDiscount)}</span>
                  </div>
                  <div className="flex items-center justify-between border-t border-outline-variant/60 pt-2">
                    <span className="font-headline text-title-lg text-on-surface">Total Payable</span>
                    <span className="font-mono text-headline-lg tabular-nums text-primary">{formatTaka(previewTotalPayable)}</span>
                  </div>
                </div>
              </>
            )}
            <p className="mt-4 font-body text-body-sm text-on-surface-variant">
              Preview only. Discount is rounded to the nearest whole Taka; the server snapshots each
              course’s fee/discount/payable at admission and returns the authoritative totals.
            </p>
          </aside>
        </div>
      )}

      {recentAdmissions.length > 0 ? (
        <section aria-labelledby="recent-admissions">
          <h2 id="recent-admissions" className="mb-3 font-headline text-title-lg text-on-surface">
            Recently admitted (this session)
          </h2>
          <DataTable columns={recentColumns} rows={recentAdmissions} rowKey={(a) => a.student.id} />
        </section>
      ) : null}
    </PageContainer>
  );
}
