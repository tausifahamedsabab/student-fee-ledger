import { useCallback, useState, type FormEvent } from 'react';
import { BookOpen, Building, Layers, Plus, Receipt } from 'lucide-react';
import { getUserMessage, isApiProblemError, mapServerFieldErrors } from '../api/errorMapping';
import { createBranch, createCourse, createProgram, getCourses, getPrograms } from '../api/services';
import type { Course, Program } from '../api/types';
import { DataTable, type DataTableColumn } from '../components/DataTable';
import { FormField } from '../components/FormField';
import { inputClassName } from '../components/formClasses';
import { PageContainer } from '../components/PageContainer';
import { StatCard } from '../components/StatCard';
import { useBranch } from '../context/BranchContext';
import { useAsyncData } from '../hooks/useAsyncData';
import { formatTaka, parseTakaInput } from '../utils/money';

export function Setup() {
  const { branches, selectedBranch, selectedBranchId, selectBranch, reloadBranches } = useBranch();

  // Programs (real API)
  const fetchPrograms = useCallback(async (): Promise<Program[]> => {
    return (await getPrograms({ pageSize: 100 })).items;
  }, []);
  const {
    data: programsData,
    loading: programsLoading,
    error: programsError,
    reload: reloadPrograms,
    setData: setProgramsData,
  } = useAsyncData(fetchPrograms);
  const programs = programsData ?? [];

  const [selectedProgramId, setSelectedProgramId] = useState<string>('');
  const effectiveProgramId = selectedProgramId || programs[0]?.id || '';
  const selectedProgram = programs.find((p) => p.id === effectiveProgramId);

  // Courses of the selected program
  const fetchCourses = useCallback(async (): Promise<Course[]> => {
    if (!effectiveProgramId) return [];
    return (await getCourses({ programId: effectiveProgramId, pageSize: 100 })).items;
  }, [effectiveProgramId]);
  const {
    data: coursesData,
    loading: coursesLoading,
    error: coursesError,
    reload: reloadCourses,
    setData: setCoursesData,
  } = useAsyncData(fetchCourses);
  const courses = coursesData ?? [];

  // Forms (branch / program / course), each with its own pending + error state.
  const [branchName, setBranchName] = useState('');
  const [branchCode, setBranchCode] = useState('');
  const [branchErrors, setBranchErrors] = useState<Record<string, string>>({});
  const [branchSubmitError, setBranchSubmitError] = useState<string | null>(null);
  const [branchSuccess, setBranchSuccess] = useState<string | null>(null);
  const [creatingBranch, setCreatingBranch] = useState(false);

  const [programName, setProgramName] = useState('');
  const [programFirstCourseName, setProgramFirstCourseName] = useState('');
  const [programFirstCourseFee, setProgramFirstCourseFee] = useState('');
  const [programErrors, setProgramErrors] = useState<Record<string, string>>({});
  const [programSubmitError, setProgramSubmitError] = useState<string | null>(null);
  const [creatingProgram, setCreatingProgram] = useState(false);

  const [courseName, setCourseName] = useState('');
  const [courseFee, setCourseFee] = useState('');
  const [courseErrors, setCourseErrors] = useState<Record<string, string>>({});
  const [courseSubmitError, setCourseSubmitError] = useState<string | null>(null);
  const [courseSuccess, setCourseSuccess] = useState<string | null>(null);
  const [creatingCourse, setCreatingCourse] = useState(false);

  const handleCreateBranch = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (creatingBranch) return;
    const errors: Record<string, string> = {};
    if (!branchName.trim()) errors.name = 'Branch name is required.';
    if (!/^[A-Za-z0-9]{3}$/.test(branchCode.trim())) {
      errors.code = 'Branch code must be exactly 3 characters (letters/digits).';
    }
    setBranchErrors(errors);
    setBranchSubmitError(null);
    setBranchSuccess(null);
    if (errors.name || errors.code) return;

    setCreatingBranch(true);
    try {
      const created = await createBranch({ name: branchName.trim(), code: branchCode.trim() });
      setBranchName('');
      setBranchCode('');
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

  const handleCreateProgram = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (creatingProgram) return;
    const errors: Record<string, string> = {};
    if (!programName.trim()) errors.name = 'Program name is required.';
    if (!programFirstCourseName.trim()) errors.firstCourseName = 'First course name is required.';
    const firstCourseFee = parseTakaInput(programFirstCourseFee);
    if (firstCourseFee === null || firstCourseFee <= 0) {
      errors.firstCourseFee = 'Enter a positive whole-Taka fee.';
    }
    setProgramErrors(errors);
    if (errors.name || errors.firstCourseName || errors.firstCourseFee || firstCourseFee === null) {
      return;
    }
    setProgramSubmitError(null);
    setCreatingProgram(true);
    try {
      const created = await createProgram({
        name: programName.trim(),
        courses: [{ name: programFirstCourseName.trim(), fee: firstCourseFee }],
      });
      setProgramsData((current) => (current ? [...current, created] : [created]));
      setSelectedProgramId(created.id);
      setProgramName('');
      setProgramFirstCourseName('');
      setProgramFirstCourseFee('');
    } catch (submitError) {
      if (isApiProblemError(submitError)) {
        setProgramErrors((current) => ({ ...current, ...mapServerFieldErrors(submitError) }));
      }
      setProgramSubmitError(getUserMessage(submitError));
    } finally {
      setCreatingProgram(false);
    }
  };

  const handleCreateCourse = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (creatingCourse || !effectiveProgramId) return;
    const errors: Record<string, string> = {};
    if (!courseName.trim()) errors.name = 'Course name is required.';
    const feeAmount = parseTakaInput(courseFee);
    if (feeAmount === null || feeAmount < 0) errors.feeAmount = 'Enter a whole-Taka amount (0 or more).';
    setCourseErrors(errors);
    setCourseSubmitError(null);
    setCourseSuccess(null);
    if (errors.name || errors.feeAmount || feeAmount === null) return;

    setCreatingCourse(true);
    try {
      const created = await createCourse({
        programId: effectiveProgramId,
        name: courseName.trim(),
        feeAmount,
      });
      setCoursesData((current) => (current ? [...current, created] : [created]));
      setCourseName('');
      setCourseFee('');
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

  const branchColumns: DataTableColumn<(typeof branches)[number]>[] = [
    {
      key: 'name',
      header: 'Branch',
      render: (branch) => (
        <span>
          <span className="block font-medium text-slate-900">{branch.name}</span>
          <span className="block font-mono text-xs text-slate-500">{branch.code}</span>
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

  const programColumns: DataTableColumn<Program>[] = [
    {
      key: 'name',
      header: 'Program',
      render: (program) => <span className="font-medium text-slate-900">{program.name}</span>,
    },
    {
      key: 'select',
      header: '',
      align: 'right',
      render: (program) =>
        program.id === effectiveProgramId ? (
          <span className="text-xs font-semibold text-indigo-600">Viewing courses</span>
        ) : (
          <button
            type="button"
            onClick={() => setSelectedProgramId(program.id)}
            className="rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 shadow-sm hover:bg-slate-50"
          >
            View courses
          </button>
        ),
    },
  ];

  const courseColumns: DataTableColumn<Course>[] = [
    {
      key: 'name',
      header: 'Course',
      render: (course) => <span className="font-medium text-slate-900">{course.name}</span>,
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
      description={`Branches, programs and courses. Active branch: ${selectedBranch?.name ?? 'none'} — switch it from the header or the branches table.`}
    >
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard title="Branches" value={String(branches.length)} subtitle="Across the school" icon={Building} tone="indigo" />
        <StatCard title="Programs" value={String(programs.length)} subtitle="Course groups" icon={Layers} tone="sky" />
        <StatCard
          title={`Courses${selectedProgram ? ` · ${selectedProgram.name}` : ''}`}
          value={String(courses.length)}
          subtitle="In the selected program"
          icon={BookOpen}
          tone="amber"
        />
        <StatCard
          title="Selected branch"
          value={selectedBranch?.code ?? '—'}
          subtitle={selectedBranch?.name ?? 'Create a branch below'}
          icon={Receipt}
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
          emptyTitle="No branches yet"
          emptyDescription="Create the first branch using the form below (code is exactly 3 characters)."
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
          {branchSuccess ? (
            <p role="status" className="mt-3 rounded-lg bg-emerald-50 px-3 py-2 text-sm text-emerald-700">{branchSuccess}</p>
          ) : null}
          {branchSubmitError ? (
            <p role="alert" className="mt-3 rounded-lg bg-rose-50 px-3 py-2 text-sm text-rose-700">{branchSubmitError}</p>
          ) : null}
          <div className="mt-4 grid gap-4 sm:grid-cols-2">
            <FormField label="Branch name" htmlFor="branch-name" required error={branchErrors.name}>
              <input id="branch-name" type="text" value={branchName} onChange={(e) => setBranchName(e.target.value)} placeholder="e.g. Main Campus" className={inputClassName(branchErrors.name)} />
            </FormField>
            <FormField label="Branch code" htmlFor="branch-code" required error={branchErrors.code} hint="Exactly 3 characters, e.g. DHK — used in receipt numbers">
              <input id="branch-code" type="text" maxLength={3} value={branchCode} onChange={(e) => setBranchCode(e.target.value.toUpperCase())} placeholder="DHK" className={inputClassName(branchErrors.code)} />
            </FormField>
          </div>
          <button type="submit" disabled={creatingBranch} className="mt-4 inline-flex items-center gap-2 rounded-lg bg-indigo-600 px-4 py-2 text-sm font-medium text-white shadow-sm hover:bg-indigo-500 disabled:cursor-not-allowed disabled:opacity-60">
            <Plus className="h-4 w-4" aria-hidden="true" />
            {creatingBranch ? 'Creating…' : 'Create branch'}
          </button>
        </form>
      </section>

      <section aria-labelledby="setup-programs">
        <h2 id="setup-programs" className="mb-3 text-base font-semibold text-slate-900">
          Programs
        </h2>
        <DataTable
          columns={programColumns}
          rows={programs}
          rowKey={(program) => program.id}
          loading={programsLoading}
          error={programsError}
          onRetry={reloadPrograms}
          emptyTitle="No programs yet"
          emptyDescription="Create a program, then add its courses below."
        />
        <form
          onSubmit={(event) => void handleCreateProgram(event)}
          noValidate
          className="mt-4 rounded-xl border border-slate-200 bg-white p-5 shadow-sm"
        >
          <h3 className="flex items-center gap-2 text-sm font-semibold text-slate-900">
            <Plus className="h-4 w-4 text-indigo-600" aria-hidden="true" />
            Create program
          </h3>
          {programSubmitError ? (
            <p role="alert" className="mt-3 rounded-lg bg-rose-50 px-3 py-2 text-sm text-rose-700">{programSubmitError}</p>
          ) : null}
          <div className="mt-4 grid gap-4 sm:grid-cols-3">
            <FormField label="Program name" htmlFor="program-name" required error={programErrors.name}>
              <input id="program-name" type="text" value={programName} onChange={(e) => setProgramName(e.target.value)} placeholder="e.g. Class 6" className={inputClassName(programErrors.name)} />
            </FormField>
            <FormField label="First course name" htmlFor="program-first-course-name" required error={programErrors.firstCourseName} hint="A program needs at least one course">
              <input id="program-first-course-name" type="text" value={programFirstCourseName} onChange={(e) => setProgramFirstCourseName(e.target.value)} placeholder="e.g. Mathematics" className={inputClassName(programErrors.firstCourseName)} />
            </FormField>
            <FormField label="First course fee (Taka)" htmlFor="program-first-course-fee" required error={programErrors.firstCourseFee} hint="Whole Taka, greater than 0">
              <input id="program-first-course-fee" type="text" inputMode="numeric" value={programFirstCourseFee} onChange={(e) => setProgramFirstCourseFee(e.target.value)} placeholder="e.g. 2500" className={inputClassName(programErrors.firstCourseFee)} />
            </FormField>
          </div>
          <button type="submit" disabled={creatingProgram} className="mt-4 inline-flex items-center gap-2 rounded-lg bg-indigo-600 px-4 py-2 text-sm font-medium text-white shadow-sm hover:bg-indigo-500 disabled:cursor-not-allowed disabled:opacity-60">
            <Plus className="h-4 w-4" aria-hidden="true" />
            {creatingProgram ? 'Creating…' : 'Create program'}
          </button>
        </form>
      </section>

      <section aria-labelledby="setup-courses">
        <h2 id="setup-courses" className="mb-3 text-base font-semibold text-slate-900">
          Courses{selectedProgram ? ` — ${selectedProgram.name}` : ''}
        </h2>
        <DataTable
          columns={courseColumns}
          rows={courses}
          rowKey={(course) => course.id}
          loading={coursesLoading}
          error={coursesError}
          onRetry={reloadCourses}
          emptyTitle="No courses in this program"
          emptyDescription="Add a course using the form below."
        />
        <form
          onSubmit={(event) => void handleCreateCourse(event)}
          noValidate
          className="mt-4 rounded-xl border border-slate-200 bg-white p-5 shadow-sm"
        >
          <h3 className="flex items-center gap-2 text-sm font-semibold text-slate-900">
            <Plus className="h-4 w-4 text-indigo-600" aria-hidden="true" />
            Add course{selectedProgram ? ` to ${selectedProgram.name}` : ''}
          </h3>
          {courseSuccess ? (
            <p role="status" className="mt-3 rounded-lg bg-emerald-50 px-3 py-2 text-sm text-emerald-700">{courseSuccess}</p>
          ) : null}
          {courseSubmitError ? (
            <p role="alert" className="mt-3 rounded-lg bg-rose-50 px-3 py-2 text-sm text-rose-700">{courseSubmitError}</p>
          ) : null}
          <div className="mt-4 grid gap-4 sm:grid-cols-2">
            <FormField label="Course name" htmlFor="course-name" required error={courseErrors.name}>
              <input id="course-name" type="text" value={courseName} onChange={(e) => setCourseName(e.target.value)} placeholder="e.g. Mathematics" className={inputClassName(courseErrors.name)} />
            </FormField>
            <FormField label="Fee amount (Taka)" htmlFor="course-fee" required error={courseErrors.feeAmount} hint="Whole Taka only, e.g. 2,500">
              <input id="course-fee" type="text" inputMode="numeric" value={courseFee} onChange={(e) => setCourseFee(e.target.value)} placeholder="e.g. 2500" className={inputClassName(courseErrors.feeAmount)} />
            </FormField>
          </div>
          <button type="submit" disabled={creatingCourse || !effectiveProgramId} className="mt-4 inline-flex items-center gap-2 rounded-lg bg-indigo-600 px-4 py-2 text-sm font-medium text-white shadow-sm hover:bg-indigo-500 disabled:cursor-not-allowed disabled:opacity-60">
            <Plus className="h-4 w-4" aria-hidden="true" />
            {creatingCourse ? 'Adding…' : 'Add course'}
          </button>
          {!effectiveProgramId ? (
            <p className="mt-2 text-xs text-slate-500">Create a program first, then add its courses.</p>
          ) : null}
        </form>
      </section>
    </PageContainer>
  );
}
