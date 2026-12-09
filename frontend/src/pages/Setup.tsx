import { useCallback, useState, type FormEvent } from 'react';
import { BookOpen, Building, CircleDollarSign, Plus, Receipt } from 'lucide-react';
import { getUserMessage, isApiProblemError, mapServerFieldErrors } from '../api/errorMapping';
import { createBranch, createCourse, getCourses } from '../api/services';
import type { Course } from '../api/types';
import { DataTable, type DataTableColumn } from '../components/DataTable';
import { inputClassName } from '../components/formClasses';
import { FormField as FormFieldLayout } from '../components/FormField';
import { PageContainer } from '../components/PageContainer';
import { StatCard } from '../components/StatCard';
import { useBranch } from '../context/BranchContext';
import { useAsyncData } from '../hooks/useAsyncData';
import { formatTaka, parseTakaInput } from '../utils/money';

interface BranchFormErrors {
  name?: string;
  code?: string;
  address?: string;
}

interface CourseFormErrors {
  name?: string;
  code?: string;
  feeAmount?: string;
  durationMonths?: string;
}

export function Setup() {
  const { branches, selectedBranch, selectedBranchId, selectBranch, reloadBranches } = useBranch();

  // Courses of the selected branch (real API).
  const fetchCourses = useCallback(async (): Promise<Course[]> => {
    if (!selectedBranchId) return [];
    const paged = await getCourses({ branchId: selectedBranchId, pageSize: 100 });
    return paged.items;
  }, [selectedBranchId]);
  const {
    data: coursesData,
    loading: coursesLoading,
    error: coursesError,
    reload: reloadCourses,
    setData: setCoursesData,
  } = useAsyncData(fetchCourses);
  const courses = coursesData ?? [];

  // Create-branch form
  const [branchName, setBranchName] = useState('');
  const [branchCode, setBranchCode] = useState('');
  const [branchAddress, setBranchAddress] = useState('');
  const [branchErrors, setBranchErrors] = useState<BranchFormErrors>({});
  const [branchSubmitError, setBranchSubmitError] = useState<string | null>(null);
  const [branchSuccess, setBranchSuccess] = useState<string | null>(null);
  const [creatingBranch, setCreatingBranch] = useState(false);

  // Create-course form
  const [courseName, setCourseName] = useState('');
  const [courseCode, setCourseCode] = useState('');
  const [courseFee, setCourseFee] = useState('');
  const [courseDuration, setCourseDuration] = useState('');
  const [courseErrors, setCourseErrors] = useState<CourseFormErrors>({});
  const [courseSubmitError, setCourseSubmitError] = useState<string | null>(null);
  const [courseSuccess, setCourseSuccess] = useState<string | null>(null);
  const [creatingCourse, setCreatingCourse] = useState(false);

  const handleCreateBranch = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (creatingBranch) return;

    const errors: BranchFormErrors = {};
    if (!branchName.trim()) errors.name = 'Branch name is required.';
    if (!branchCode.trim()) errors.code = 'Branch code is required.';
    setBranchErrors(errors);
    setBranchSubmitError(null);
    setBranchSuccess(null);
    if (errors.name || errors.code) return;

    setCreatingBranch(true);
    try {
      const created = await createBranch({
        name: branchName.trim(),
        code: branchCode.trim(),
        address: branchAddress.trim() || null,
      });
      setBranchName('');
      setBranchCode('');
      setBranchAddress('');
      setBranchSuccess(`Branch “${created.name}” (${created.code}) created.`);
      reloadBranches();
      selectBranch(created.id);
    } catch (submitError) {
      if (isApiProblemError(submitError)) {
        setBranchErrors((current) => ({ ...current, ...mapServerFieldErrors(submitError) }));
      }
      setBranchSubmitError(getUserMessage(submitError));
    } finally {
      setCreatingBranch(false);
    }
  };

  const handleCreateCourse = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (creatingCourse || !selectedBranchId) return;

    const errors: CourseFormErrors = {};
    if (!courseName.trim()) errors.name = 'Course name is required.';
    if (!courseCode.trim()) errors.code = 'Course code is required.';
    const feeAmount = parseTakaInput(courseFee);
    if (feeAmount === null || feeAmount < 0) {
      errors.feeAmount = 'Enter a whole-Taka amount (0 or more).';
    }
    let durationMonths: number | null = null;
    if (courseDuration.trim() !== '') {
      const parsed = Number(courseDuration);
      if (!Number.isInteger(parsed) || parsed <= 0) {
        errors.durationMonths = 'Duration must be a positive whole number of months.';
      } else {
        durationMonths = parsed;
      }
    }
    setCourseErrors(errors);
    setCourseSubmitError(null);
    setCourseSuccess(null);
    if (errors.name || errors.code || errors.feeAmount || errors.durationMonths || feeAmount === null) {
      return;
    }

    setCreatingCourse(true);
    try {
      const created = await createCourse({
        branchId: selectedBranchId,
        name: courseName.trim(),
        code: courseCode.trim(),
        feeAmount,
        durationMonths,
      });
      setCoursesData((current) => (current ? [...current, created] : [created]));
      setCourseName('');
      setCourseCode('');
      setCourseFee('');
      setCourseDuration('');
      setCourseSuccess(`Course “${created.name}” added at ${formatTaka(created.feeAmount)}.`);
    } catch (submitError) {
      if (isApiProblemError(submitError)) {
        setCourseErrors((current) => ({ ...current, ...mapServerFieldErrors(submitError) }));
      }
      setCourseSubmitError(getUserMessage(submitError));
    } finally {
      setCreatingCourse(false);
    }
  };

  if (!selectedBranch && branches.length === 0) {
    return (
      <PageContainer title="Setup" description="Branches and courses">
        <p className="text-sm text-slate-500">
          No branches yet. Create the first branch below to get started.
        </p>
        <form
          onSubmit={(event) => void handleCreateBranch(event)}
          noValidate
          className="max-w-xl rounded-xl border border-slate-200 bg-white p-5 shadow-sm"
        >
          <BranchFormFields
            name={branchName}
            setName={setBranchName}
            code={branchCode}
            setCode={setBranchCode}
            address={branchAddress}
            setAddress={setBranchAddress}
            errors={branchErrors}
            submitError={branchSubmitError}
            success={branchSuccess}
            submitting={creatingBranch}
          />
        </form>
      </PageContainer>
    );
  }

  if (!selectedBranch) return null;

  const branchColumns: DataTableColumn<(typeof branches)[number]>[] = [
    {
      key: 'name',
      header: 'Branch',
      render: (branch) => (
        <span>
          <span className="block font-medium text-slate-900">{branch.name}</span>
          <span className="block text-xs text-slate-500">Code: {branch.code}</span>
        </span>
      ),
    },
    {
      key: 'address',
      header: 'Address',
      render: (branch) => branch.address ?? '—',
    },
    {
      key: 'status',
      header: 'Status',
      render: (branch) => (
        <span
          className={`inline-flex rounded-full px-2 py-0.5 text-xs font-medium ${
            branch.isActive
              ? 'bg-emerald-50 text-emerald-700 ring-1 ring-emerald-200'
              : 'bg-slate-100 text-slate-500 ring-1 ring-slate-200'
          }`}
        >
          {branch.isActive ? 'Active' : 'Inactive'}
        </span>
      ),
    },
    {
      key: 'select',
      header: '',
      align: 'right',
      render: (branch) =>
        branch.id === selectedBranchId ? (
          <span className="text-xs font-semibold text-indigo-600">Selected</span>
        ) : (
          <button
            type="button"
            onClick={() => selectBranch(branch.id)}
            className="rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 shadow-sm hover:bg-slate-50"
          >
            Select
          </button>
        ),
    },
  ];

  const courseColumns: DataTableColumn<Course>[] = [
    {
      key: 'name',
      header: 'Course',
      render: (course) => (
        <span>
          <span className="block font-medium text-slate-900">{course.name}</span>
          <span className="block text-xs text-slate-500">{course.code}</span>
        </span>
      ),
    },
    {
      key: 'duration',
      header: 'Duration',
      render: (course) => (course.durationMonths ? `${course.durationMonths} months` : '—'),
    },
    {
      key: 'status',
      header: 'Status',
      render: (course) => (
        <span
          className={`inline-flex rounded-full px-2 py-0.5 text-xs font-medium ${
            course.isActive
              ? 'bg-emerald-50 text-emerald-700 ring-1 ring-emerald-200'
              : 'bg-slate-100 text-slate-500 ring-1 ring-slate-200'
          }`}
        >
          {course.isActive ? 'Active' : 'Inactive'}
        </span>
      ),
    },
    {
      key: 'fee',
      header: 'Fee',
      align: 'right',
      render: (course) => <span className="font-semibold text-slate-900">{formatTaka(course.feeAmount)}</span>,
    },
  ];

  return (
    <PageContainer
      title="Setup"
      description={`Branches and courses. Currently configuring: ${selectedBranch.name} — switch branch from the header or the table below.`}
    >
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard title="Branches" value={String(branches.length)} subtitle="Across the school" icon={Building} tone="indigo" />
        <StatCard title="Courses in branch" value={String(courses.length)} subtitle={selectedBranch.name} icon={BookOpen} tone="sky" />
        <StatCard title="Active courses" value={String(courses.filter((c) => c.isActive).length)} subtitle={selectedBranch.code} icon={Receipt} tone="amber" />
        <StatCard
          title="Selected branch"
          value={selectedBranch.code}
          subtitle={selectedBranch.name}
          icon={CircleDollarSign}
          tone="emerald"
        />
      </div>

      <section aria-labelledby="setup-branches">
        <h2 id="setup-branches" className="mb-3 text-base font-semibold text-slate-900">
          Branches
        </h2>
        <DataTable
          columns={branchColumns}
          rows={branches}
          rowKey={(branch) => branch.id}
          emptyTitle="No branches configured"
          emptyDescription="Add the first branch using the form below."
        />

        <form
          onSubmit={(event) => void handleCreateBranch(event)}
          noValidate
          className="mt-4 rounded-xl border border-slate-200 bg-white p-5 shadow-sm"
        >
          <h3 className="flex items-center gap-2 text-sm font-semibold text-slate-900">
            <Plus className="h-4 w-4 text-indigo-600" aria-hidden="true" />
            Create branch
          </h3>
          <div className="mt-4">
            <BranchFormFields
              name={branchName}
              setName={setBranchName}
              code={branchCode}
              setCode={setBranchCode}
              address={branchAddress}
              setAddress={setBranchAddress}
              errors={branchErrors}
              submitError={branchSubmitError}
              success={branchSuccess}
              submitting={creatingBranch}
            />
          </div>
        </form>
      </section>

      <section aria-labelledby="setup-courses">
        <h2 id="setup-courses" className="mb-3 text-base font-semibold text-slate-900">
          Courses — {selectedBranch.name}
        </h2>
        <DataTable
          columns={courseColumns}
          rows={courses}
          rowKey={(course) => course.id}
          loading={coursesLoading}
          error={coursesError}
          onRetry={reloadCourses}
          emptyTitle="No courses yet"
          emptyDescription="Add a course using the form below."
        />

        <form
          onSubmit={(event) => void handleCreateCourse(event)}
          noValidate
          className="mt-4 rounded-xl border border-slate-200 bg-white p-5 shadow-sm"
        >
          <h3 className="flex items-center gap-2 text-sm font-semibold text-slate-900">
            <Plus className="h-4 w-4 text-indigo-600" aria-hidden="true" />
            Add course to {selectedBranch.name}
          </h3>
          {courseSuccess ? (
            <p role="status" className="mt-3 rounded-lg bg-emerald-50 px-3 py-2 text-sm text-emerald-700">
              {courseSuccess}
            </p>
          ) : null}
          {courseSubmitError ? (
            <p role="alert" className="mt-3 rounded-lg bg-rose-50 px-3 py-2 text-sm text-rose-700">
              {courseSubmitError}
            </p>
          ) : null}
          <div className="mt-4 grid gap-4 sm:grid-cols-2">
            <FormFieldLayout label="Course name" htmlFor="course-name" required error={courseErrors.name}>
              <input
                id="course-name"
                type="text"
                value={courseName}
                onChange={(event) => setCourseName(event.target.value)}
                placeholder="e.g. Mathematics"
                className={inputClassName(courseErrors.name)}
              />
            </FormFieldLayout>
            <FormFieldLayout label="Course code" htmlFor="course-code" required error={courseErrors.code} hint="Unique within this branch">
              <input
                id="course-code"
                type="text"
                value={courseCode}
                onChange={(event) => setCourseCode(event.target.value)}
                placeholder="e.g. MATH-6"
                className={inputClassName(courseErrors.code)}
              />
            </FormFieldLayout>
            <FormFieldLayout label="Fee amount (Taka)" htmlFor="course-fee" required error={courseErrors.feeAmount} hint="Whole Taka only, e.g. 2,500">
              <input
                id="course-fee"
                type="text"
                inputMode="numeric"
                value={courseFee}
                onChange={(event) => setCourseFee(event.target.value)}
                placeholder="e.g. 2500"
                className={inputClassName(courseErrors.feeAmount)}
              />
            </FormFieldLayout>
            <FormFieldLayout label="Duration (months, optional)" htmlFor="course-duration" error={courseErrors.durationMonths}>
              <input
                id="course-duration"
                type="text"
                inputMode="numeric"
                value={courseDuration}
                onChange={(event) => setCourseDuration(event.target.value)}
                placeholder="e.g. 12"
                className={inputClassName(courseErrors.durationMonths)}
              />
            </FormFieldLayout>
          </div>
          <button
            type="submit"
            disabled={creatingCourse}
            className="mt-4 inline-flex items-center gap-2 rounded-lg bg-indigo-600 px-4 py-2 text-sm font-medium text-white shadow-sm hover:bg-indigo-500 disabled:cursor-not-allowed disabled:opacity-60"
          >
            <Plus className="h-4 w-4" aria-hidden="true" />
            {creatingCourse ? 'Adding…' : 'Add course'}
          </button>
        </form>
      </section>
    </PageContainer>
  );
}

interface BranchFormFieldsProps {
  name: string;
  setName: (value: string) => void;
  code: string;
  setCode: (value: string) => void;
  address: string;
  setAddress: (value: string) => void;
  errors: BranchFormErrors;
  submitError: string | null;
  success: string | null;
  submitting: boolean;
}

function BranchFormFields(props: BranchFormFieldsProps) {
  return (
    <>
      {props.success ? (
        <p role="status" className="mb-3 rounded-lg bg-emerald-50 px-3 py-2 text-sm text-emerald-700">
          {props.success}
        </p>
      ) : null}
      {props.submitError ? (
        <p role="alert" className="mb-3 rounded-lg bg-rose-50 px-3 py-2 text-sm text-rose-700">
          {props.submitError}
        </p>
      ) : null}
      <div className="grid gap-4 sm:grid-cols-2">
        <FormFieldLayout label="Branch name" htmlFor="branch-name" required error={props.errors.name}>
          <input
            id="branch-name"
            type="text"
            value={props.name}
            onChange={(event) => props.setName(event.target.value)}
            placeholder="e.g. Main Campus"
            className={inputClassName(props.errors.name)}
          />
        </FormFieldLayout>
        <FormFieldLayout label="Branch code" htmlFor="branch-code" required error={props.errors.code} hint="Short unique code, e.g. MAIN">
          <input
            id="branch-code"
            type="text"
            value={props.code}
            onChange={(event) => props.setCode(event.target.value)}
            placeholder="e.g. MAIN"
            className={inputClassName(props.errors.code)}
          />
        </FormFieldLayout>
        <div className="sm:col-span-2">
          <FormFieldLayout label="Address (optional)" htmlFor="branch-address" error={props.errors.address}>
            <input
              id="branch-address"
              type="text"
              value={props.address}
              onChange={(event) => props.setAddress(event.target.value)}
              placeholder="House / road / area, city"
              className={inputClassName(props.errors.address)}
            />
          </FormFieldLayout>
        </div>
      </div>
      <button
        type="submit"
        disabled={props.submitting}
        className="mt-4 inline-flex items-center gap-2 rounded-lg bg-indigo-600 px-4 py-2 text-sm font-medium text-white shadow-sm hover:bg-indigo-500 disabled:cursor-not-allowed disabled:opacity-60"
      >
        <Plus className="h-4 w-4" aria-hidden="true" />
        {props.submitting ? 'Creating…' : 'Create branch'}
      </button>
    </>
  );
}
