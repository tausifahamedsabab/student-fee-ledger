import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { getUserMessage, isApiProblemError, mapServerFieldErrors } from '../api/errorMapping';
import {
  createBranch,
  createCourse,
  createProgram,
  getPrograms,
  setProgramActive,
  updateCourseFee,
} from '../api/services';
import type { Program, ProgramCourse } from '../api/types';
import { DataTable, type DataTableColumn } from '../components/DataTable';
import { FormField } from '../components/FormField';
import { MSIcon } from '../components/MSIcon';
import { PageContainer } from '../components/PageContainer';
import { ErrorState } from '../components/StateViews';
import { useToast } from '../components/Toast';
import {
  inputClassName,
  PRIMARY_BUTTON_CLASSES,
  SECONDARY_BUTTON_CLASSES,
} from '../components/formClasses';
import { useBranch } from '../context/BranchContext';
import { useAsyncData } from '../hooks/useAsyncData';
import { formatTaka, parseTakaInput } from '../utils/money';

interface ProgramCourseDraft {
  name: string;
  fee: string;
}

interface EditingCourse {
  programId: string;
  course: ProgramCourse;
}

export function Setup() {
  const { branches, selectedBranchId, selectBranch, reloadBranches } = useBranch();
  const toast = useToast();

  // Programs with embedded courses (real API). The main list shows active
  // programs only; archived ones live in their own collapsed section below.
  const fetchPrograms = useCallback(async (): Promise<Program[]> => {
    return (await getPrograms({ pageSize: 100, isActive: true })).items;
  }, []);
  const {
    data: programsData,
    loading: programsLoading,
    error: programsError,
    reload: reloadPrograms,
    setData: setProgramsData,
  } = useAsyncData(fetchPrograms);
  const programs = programsData ?? [];

  const fetchArchivedPrograms = useCallback(async (): Promise<Program[]> => {
    return (await getPrograms({ pageSize: 100, isActive: false })).items;
  }, []);
  const {
    data: archivedProgramsData,
    loading: archivedProgramsLoading,
    reload: reloadArchivedPrograms,
  } = useAsyncData(fetchArchivedPrograms);
  const archivedPrograms = archivedProgramsData ?? [];

  const [selectedProgramId, setSelectedProgramId] = useState<string>('');
  const effectiveProgramId = selectedProgramId || programs[0]?.id || '';
  const selectedProgram = programs.find((p) => p.id === effectiveProgramId);
  const totalCourses = programs.reduce((sum, p) => sum + (p.courses?.length ?? 0), 0);

  // Expandable program cards: first program expanded by default.
  const [expandedIds, setExpandedIds] = useState<ReadonlySet<string>>(new Set());
  const [expansionInitialized, setExpansionInitialized] = useState(false);
  useEffect(() => {
    if (!expansionInitialized && programsData && programsData.length > 0) {
      setExpandedIds(new Set([programsData[0]!.id]));
      setExpansionInitialized(true);
    }
  }, [programsData, expansionInitialized]);

  const toggleProgram = (programId: string) => {
    setSelectedProgramId(programId);
    setExpandedIds((current) => {
      const next = new Set(current);
      if (next.has(programId)) next.delete(programId);
      else next.add(programId);
      return next;
    });
  };

  // --- Edit fee modal -------------------------------------------------------
  const [editingCourse, setEditingCourse] = useState<EditingCourse | null>(null);
  const [editFeeValue, setEditFeeValue] = useState('');
  const [editFeeError, setEditFeeError] = useState<string | undefined>(undefined);
  const [editFeeSubmitError, setEditFeeSubmitError] = useState<string | null>(null);
  const [savingFee, setSavingFee] = useState(false);

  const openEditFee = (programId: string, course: ProgramCourse) => {
    setEditingCourse({ programId, course });
    setEditFeeValue(String(course.feeAmount));
    setEditFeeError(undefined);
    setEditFeeSubmitError(null);
  };

  const handleEditFee = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!editingCourse || savingFee) return;
    const fee = parseTakaInput(editFeeValue);
    if (fee === null || fee <= 0) {
      setEditFeeError('Enter a valid fee greater than ৳0.');
      return;
    }
    setEditFeeError(undefined);
    setEditFeeSubmitError(null);
    setSavingFee(true);
    try {
      const updated = await updateCourseFee(editingCourse.course.id, fee);
      setProgramsData((current) =>
        current?.map((program) =>
          program.id !== editingCourse.programId
            ? program
            : {
                ...program,
                courses: (program.courses ?? []).map((course) =>
                  course.id === updated.id ? { ...course, feeAmount: updated.feeAmount } : course,
                ),
              },
        ) ?? current,
      );
      toast.success(`Fee for “${updated.name}” updated to ${formatTaka(updated.feeAmount)}.`);
      setEditingCourse(null);
    } catch (submitError) {
      setEditFeeSubmitError(getUserMessage(submitError));
    } finally {
      setSavingFee(false);
    }
  };

  // --- Branch form ----------------------------------------------------------
  const [branchName, setBranchName] = useState('');
  const [branchCode, setBranchCode] = useState('');
  const [branchErrors, setBranchErrors] = useState<Record<string, string>>({});
  const [branchSubmitError, setBranchSubmitError] = useState<string | null>(null);
  const [branchSuccess, setBranchSuccess] = useState<string | null>(null);
  const [creatingBranch, setCreatingBranch] = useState(false);

  const handleCreateBranch = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (creatingBranch) return;
    const errors: Record<string, string> = {};
    if (!branchName.trim()) errors.name = 'Branch name is required.';
    if (!/^\d{3}$/.test(branchCode.trim())) {
      errors.code = 'Branch code must be exactly 3 numeric digits.';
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
      const message = `Branch “${created.name}” (${created.code}) created.`;
      setBranchSuccess(message);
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

  // --- Program form (with dynamic course rows) ------------------------------
  const [programName, setProgramName] = useState('');
  const [courseDrafts, setCourseDrafts] = useState<ProgramCourseDraft[]>([{ name: '', fee: '' }]);
  const [programErrors, setProgramErrors] = useState<Record<string, string>>({});
  const [programSubmitError, setProgramSubmitError] = useState<string | null>(null);
  const [creatingProgram, setCreatingProgram] = useState(false);

  const updateDraft = (index: number, field: keyof ProgramCourseDraft, value: string) => {
    setCourseDrafts((current) =>
      current.map((draft, i) => (i === index ? { ...draft, [field]: value } : draft)),
    );
  };

  const handleCreateProgram = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (creatingProgram) return;
    const errors: Record<string, string> = {};
    if (!programName.trim()) errors.name = 'Program name is required.';
    const courses: { name: string; fee: number }[] = [];
    courseDrafts.forEach((draft, index) => {
      const nameKey = index === 0 ? 'firstCourseName' : `courseName${index}`;
      const feeKey = index === 0 ? 'firstCourseFee' : `courseFee${index}`;
      if (!draft.name.trim()) errors[nameKey] = 'Course name is required.';
      const fee = parseTakaInput(draft.fee);
      if (fee === null || fee <= 0) {
        errors[feeKey] = 'Enter a positive whole-Taka fee.';
      } else {
        courses.push({ name: draft.name.trim(), fee });
      }
    });
    setProgramErrors(errors);
    if (Object.keys(errors).length > 0 || courses.length !== courseDrafts.length) return;

    setProgramSubmitError(null);
    setCreatingProgram(true);
    try {
      const created = await createProgram({ name: programName.trim(), courses });
      setProgramsData((current) => (current ? [...current, created] : [created]));
      setSelectedProgramId(created.id);
      setExpandedIds((current) => new Set(current).add(created.id));
      setProgramName('');
      setCourseDrafts([{ name: '', fee: '' }]);
      toast.success(`Program “${created.name}” created with ${courses.length} course(s).`);
    } catch (submitError) {
      if (isApiProblemError(submitError)) {
        setProgramErrors((current) => ({ ...current, ...mapServerFieldErrors(submitError) }));
      }
      setProgramSubmitError(getUserMessage(submitError));
    } finally {
      setCreatingProgram(false);
    }
  };

  // --- Add course form ------------------------------------------------------
  const [courseName, setCourseName] = useState('');
  const [courseFee, setCourseFee] = useState('');
  const [courseErrors, setCourseErrors] = useState<Record<string, string>>({});
  const [courseSubmitError, setCourseSubmitError] = useState<string | null>(null);
  const [courseSuccess, setCourseSuccess] = useState<string | null>(null);
  const [creatingCourse, setCreatingCourse] = useState(false);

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
      setProgramsData((current) =>
        current?.map((program) =>
          program.id !== effectiveProgramId
            ? program
            : { ...program, courses: [...(program.courses ?? []), { id: created.id, name: created.name, feeAmount: created.feeAmount }] },
        ) ?? current,
      );
      setExpandedIds((current) => new Set(current).add(effectiveProgramId));
      setCourseName('');
      setCourseFee('');
      const message = `Course “${created.name}” added at ${formatTaka(created.feeAmount)}.`;
      setCourseSuccess(message);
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
      header: 'Name',
      render: (branch) => <span className="font-title text-title-sm text-on-surface">{branch.name}</span>,
    },
    {
      key: 'code',
      header: 'Code',
      render: (branch) => <span className="font-mono text-mono-md tabular-nums text-on-surface">{branch.code}</span>,
    },
    {
      key: 'select',
      header: '',
      align: 'right',
      render: (branch) =>
        branch.id === selectedBranchId ? (
          <span className="font-label text-label-md text-primary">Selected</span>
        ) : (
          <button
            type="button"
            onClick={() => selectBranch(branch.id)}
            className={SECONDARY_BUTTON_CLASSES}
          >
            Select
          </button>
        ),
    },
  ];

  // Soft-archive / restore: the program (and all history) is preserved; it
  // only moves between the active list and the Archived Programs section.
  const handleToggleActive = async (program: Program) => {
    try {
      const updated = await setProgramActive(program.id, !program.isActive);
      toast.success(
        updated.isActive
          ? `Program "${updated.name}" restored.`
          : `Program "${updated.name}" archived. Existing students and payments are unaffected.`,
      );
      if (!updated.isActive && program.id === effectiveProgramId) {
        setSelectedProgramId('');
      }
      void reloadPrograms();
      void reloadArchivedPrograms();
    } catch (toggleError) {
      toast.error(getUserMessage(toggleError));
    }
  };

  const renderProgramCard = (program: Program) => {
    const expanded = expandedIds.has(program.id);
    const programCourses = program.courses ?? [];
    return (
      <div
        key={program.id}
        className="overflow-hidden rounded-xl border border-outline-variant bg-surface-container-lowest"
      >
        <button
          type="button"
          onClick={() => toggleProgram(program.id)}
          aria-expanded={expanded}
          className="flex w-full items-center justify-between gap-4 bg-surface-container-lowest px-6 py-4 text-left transition-colors duration-100 hover:bg-surface-container-low/60"
        >
          <span className="flex min-w-0 items-center gap-2">
            <MSIcon
              name={expanded ? 'expand_more' : 'chevron_right'}
              className="shrink-0 text-[20px] text-primary"
            />
            <span className="truncate font-headline text-title-md text-on-surface">{program.name}</span>
            {program.id === effectiveProgramId ? (
              <span className="hidden shrink-0 rounded-full bg-secondary-container px-2 py-0.5 font-label text-label-sm text-on-secondary-container sm:inline-flex">
                Selected
              </span>
            ) : null}
          </span>
          <span className="shrink-0 font-label text-label-md text-on-surface-variant">
            {programCourses.length} courses
          </span>
        </button>
        {expanded ? (
          <div className="border-t border-outline-variant">
            <div className="flex items-center justify-end border-b border-outline-variant/60 px-6 py-2">
              <button
                type="button"
                onClick={() => void handleToggleActive(program)}
                className="font-label text-label-md text-primary hover:underline"
              >
                {program.isActive ? 'Archive program' : 'Restore program'}
              </button>
            </div>
            <div className="w-full overflow-x-auto">
              <table className="w-full border-collapse text-left">
                <thead className="border-b border-outline-variant bg-surface-container-low">
                  <tr>
                    <th className="px-6 py-2 font-label text-label-md text-on-surface-variant">Course name</th>
                    <th className="px-6 py-2 text-right font-label text-label-md text-on-surface-variant">Fee (৳)</th>
                    <th className="w-[140px] px-6 py-2 text-right font-label text-label-md text-on-surface-variant">Action</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-outline-variant/60">
                  {programCourses.length === 0 ? (
                    <tr>
                      <td colSpan={3} className="px-6 py-4 font-body text-body-md text-on-surface-variant">
                        No courses in this program yet — add one below.
                      </td>
                    </tr>
                  ) : (
                    programCourses.map((course) => (
                      <tr key={course.id} className="transition-colors duration-100 hover:bg-surface-container-low/40">
                        <td className="px-6 py-3 font-body text-body-md text-on-surface">{course.name}</td>
                        <td className="px-6 py-3 text-right font-mono text-mono-md tabular-nums text-on-surface">
                          {formatTaka(course.feeAmount)}
                        </td>
                        <td className="px-6 py-3 text-right">
                          <button
                            type="button"
                            onClick={() => openEditFee(program.id, course)}
                            aria-label={`Edit fee for ${course.name}`}
                            className="font-label text-label-md text-primary hover:underline"
                          >
                            Edit fee
                          </button>
                        </td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          </div>
        ) : null}
      </div>
    );
  };

  return (
    <PageContainer
      title="Setup"
      description="Configure training programs, course fees, and institute branches."
      actions={
        <a href="#setup-program-form" className={PRIMARY_BUTTON_CLASSES}>
          <MSIcon name="add" className="text-[20px]" />
          Create Program
        </a>
      }
    >
      {/* Reference tabs (anchor navigation; all sections stay on one page) */}
      <div className="flex flex-wrap items-center gap-2 border-b border-outline-variant" role="tablist" aria-label="Setup sections">
        <a
          href="#setup-programs"
          role="tab"
          aria-selected="true"
          className="inline-flex items-center gap-2 border-b-2 border-primary px-4 py-2 font-label text-label-lg text-primary"
        >
          Programs &amp; Courses
          <span className="inline-flex h-6 min-w-[24px] items-center justify-center rounded-full bg-secondary-container px-1.5 font-label text-label-sm tabular-nums text-on-secondary-container">
            {programs.length}
          </span>
        </a>
        <a
          href="#setup-branches"
          role="tab"
          aria-selected="false"
          className="inline-flex items-center gap-2 border-b-2 border-transparent px-4 py-2 font-label text-label-lg text-on-surface-variant hover:text-on-surface"
        >
          Branches
          <span className="inline-flex h-6 min-w-[24px] items-center justify-center rounded-full bg-secondary-container px-1.5 font-label text-label-sm tabular-nums text-on-secondary-container">
            {branches.length}
          </span>
        </a>
      </div>

      {/* Programs & courses */}
      <section id="setup-programs" aria-labelledby="setup-programs-heading" className="flex scroll-mt-24 flex-col gap-4">
        <h2 id="setup-programs-heading" className="font-headline text-title-lg text-on-surface">
          Programs &amp; Courses
        </h2>

        {programsLoading ? (
          <div className="space-y-3" aria-label="Loading programs">
            <div className="h-16 animate-pulse rounded-xl bg-surface-container" />
            <div className="h-16 animate-pulse rounded-xl bg-surface-container" />
          </div>
        ) : programsError ? (
          <div className="rounded-xl border border-outline-variant bg-surface-container-lowest">
            <ErrorState message={programsError} onRetry={reloadPrograms} />
          </div>
        ) : programs.length === 0 ? (
          <p className="rounded-xl border border-outline-variant bg-surface-container-lowest px-6 py-8 text-center font-body text-body-md text-on-surface-variant">
            No programs yet. Create a program below, then add its courses.
          </p>
        ) : (
          programs.map(renderProgramCard))}

        <p className="px-1 font-body text-body-sm text-on-surface-variant">
          Click a program card to expand or collapse its courses · {totalCourses} courses across {programs.length} active programs
        </p>

        {/* Archived programs: soft-hidden from active lists and admissions;
            their courses, students, and payment history remain intact. */}
        {!archivedProgramsLoading && archivedPrograms.length > 0 ? (
          <details className="overflow-hidden rounded-xl border border-outline-variant bg-surface-container-lowest">
            <summary className="cursor-pointer px-6 py-4 font-headline text-title-md text-on-surface">
              Archived Programs ({archivedPrograms.length})
            </summary>
            <div className="flex flex-col gap-4 border-t border-outline-variant p-4">
              {archivedPrograms.map(renderProgramCard)}
            </div>
          </details>
        ) : null}

        {/* Create program */}
        <form
          id="setup-program-form"
          onSubmit={(event) => void handleCreateProgram(event)}
          noValidate
          className="scroll-mt-24 rounded-xl border border-outline-variant bg-surface-container-lowest p-6"
        >
          <h3 className="flex items-center gap-2 font-headline text-title-md text-on-surface">
            <MSIcon name="add" className="text-[20px] text-primary" />
            Create program
          </h3>
          {programSubmitError ? (
            <p role="alert" className="mt-3 rounded-lg bg-error-container/40 px-3 py-2 font-body text-body-md text-on-error-container">{programSubmitError}</p>
          ) : null}
          <div className="mt-4">
            <FormField label="Program name" htmlFor="program-name" required error={programErrors.name}>
              <input id="program-name" type="text" value={programName} onChange={(e) => setProgramName(e.target.value)} placeholder="e.g., Web Development - Spring 2027 Batch" className={inputClassName(programErrors.name)} />
            </FormField>
          </div>
          <div className="mt-4 flex flex-col gap-3">
            <div className="flex items-center justify-between">
              <span className="font-label text-label-md text-on-surface">Courses</span>
              <button
                type="button"
                onClick={() => setCourseDrafts((current) => [...current, { name: '', fee: '' }])}
                className="inline-flex items-center gap-1 font-label text-label-md text-primary hover:underline"
              >
                <MSIcon name="add" className="text-[16px]" />
                Add another course
              </button>
            </div>
            {courseDrafts.map((draft, index) => {
              const nameKey = index === 0 ? 'firstCourseName' : `courseName${index}`;
              const feeKey = index === 0 ? 'firstCourseFee' : `courseFee${index}`;
              return (
                <div key={index} className="grid gap-3 sm:grid-cols-[minmax(0,1fr)_220px_40px] sm:items-start">
                  <FormField
                    label={index === 0 ? 'First course name' : `Course ${index + 1} name`}
                    htmlFor={`program-course-name-${index}`}
                    required
                    error={programErrors[nameKey]}
                    hint={index === 0 ? 'A program needs at least one course' : undefined}
                  >
                    <input
                      id={`program-course-name-${index}`}
                      type="text"
                      value={draft.name}
                      onChange={(e) => updateDraft(index, 'name', e.target.value)}
                      placeholder="Course name"
                      className={inputClassName(programErrors[nameKey])}
                    />
                  </FormField>
                  <FormField
                    label={index === 0 ? 'First course fee (Taka)' : `Course ${index + 1} fee (Taka)`}
                    htmlFor={`program-course-fee-${index}`}
                    required
                    error={programErrors[feeKey]}
                    hint={index === 0 ? 'Whole Taka, greater than 0' : undefined}
                  >
                    <input
                      id={`program-course-fee-${index}`}
                      type="text"
                      inputMode="numeric"
                      value={draft.fee}
                      onChange={(e) => updateDraft(index, 'fee', e.target.value)}
                      placeholder="Fee (৳)"
                      className={`${inputClassName(programErrors[feeKey])} text-right font-mono tabular-nums`}
                    />
                  </FormField>
                  <div className="flex justify-end pt-6">
                    {courseDrafts.length > 1 ? (
                      <button
                        type="button"
                        aria-label={`Remove course ${index + 1}`}
                        onClick={() => setCourseDrafts((current) => current.filter((_, i) => i !== index))}
                        className="inline-flex h-9 w-9 items-center justify-center rounded-lg text-on-surface-variant hover:bg-error-container hover:text-on-error-container"
                      >
                        <MSIcon name="delete" className="text-[18px]" />
                      </button>
                    ) : null}
                  </div>
                </div>
              );
            })}
          </div>
          <button type="submit" disabled={creatingProgram} className={`${PRIMARY_BUTTON_CLASSES} mt-4`}>
            <MSIcon name="add" className="text-[18px]" />
            {creatingProgram ? 'Creating…' : 'Create program'}
          </button>
        </form>

        {/* Add course to selected program */}
        <form
          onSubmit={(event) => void handleCreateCourse(event)}
          noValidate
          className="rounded-xl border border-outline-variant bg-surface-container-lowest p-6"
        >
          <h3 className="flex items-center gap-2 font-headline text-title-md text-on-surface">
            <MSIcon name="add" className="text-[20px] text-primary" />
            Add course{selectedProgram ? ` to ${selectedProgram.name}` : ''}
          </h3>
          {courseSuccess ? (
            <p role="status" className="mt-3 rounded-lg bg-success-container/40 px-3 py-2 font-body text-body-md text-on-success-container">{courseSuccess}</p>
          ) : null}
          {courseSubmitError ? (
            <p role="alert" className="mt-3 rounded-lg bg-error-container/40 px-3 py-2 font-body text-body-md text-on-error-container">{courseSubmitError}</p>
          ) : null}
          <div className="mt-4 grid gap-4 sm:grid-cols-3">
            <FormField label="Program" htmlFor="add-course-program" required>
              <select
                id="add-course-program"
                value={effectiveProgramId}
                disabled={programs.length === 0}
                onChange={(e) => setSelectedProgramId(e.target.value)}
                className={inputClassName()}
              >
                {programs.length === 0 ? (
                  <option value="">No programs configured</option>
                ) : (
                  programs.map((program) => (
                    <option key={program.id} value={program.id}>
                      {program.name}
                    </option>
                  ))
                )}
              </select>
            </FormField>
            <FormField label="Course name" htmlFor="course-name" required error={courseErrors.name}>
              <input id="course-name" type="text" value={courseName} onChange={(e) => setCourseName(e.target.value)} placeholder="e.g. Mathematics" className={inputClassName(courseErrors.name)} />
            </FormField>
            <FormField label="Fee amount (Taka)" htmlFor="course-fee" required error={courseErrors.feeAmount} hint="Whole Taka only, e.g. 2,500">
              <input id="course-fee" type="text" inputMode="numeric" value={courseFee} onChange={(e) => setCourseFee(e.target.value)} placeholder="e.g. 2500" className={`${inputClassName(courseErrors.feeAmount)} text-right font-mono tabular-nums`} />
            </FormField>
          </div>
          <button type="submit" disabled={creatingCourse || !effectiveProgramId} className={`${PRIMARY_BUTTON_CLASSES} mt-4`}>
            <MSIcon name="add" className="text-[18px]" />
            {creatingCourse ? 'Adding…' : 'Add course'}
          </button>
          {!effectiveProgramId ? (
            <p className="mt-2 font-body text-body-sm text-on-surface-variant">Create a program first, then add its courses.</p>
          ) : null}
        </form>
      </section>

      {/* Branches */}
      <section id="setup-branches" aria-labelledby="setup-branches-heading" className="flex scroll-mt-24 flex-col gap-4">
        <h2 id="setup-branches-heading" className="font-headline text-title-lg text-on-surface">
          Branches
        </h2>
        <form
          onSubmit={(event) => void handleCreateBranch(event)}
          noValidate
          className="rounded-xl border border-outline-variant bg-surface-container-lowest p-6"
        >
          <h3 className="font-headline text-title-md text-on-surface">Add Branch</h3>
          {branchSuccess ? (
            <p role="status" className="mt-3 rounded-lg bg-success-container/40 px-3 py-2 font-body text-body-md text-on-success-container">{branchSuccess}</p>
          ) : null}
          {branchSubmitError ? (
            <p role="alert" className="mt-3 rounded-lg bg-error-container/40 px-3 py-2 font-body text-body-md text-on-error-container">{branchSubmitError}</p>
          ) : null}
          <div className="mt-4 grid items-start gap-4 md:grid-cols-12">
            <div className="md:col-span-5">
              <FormField label="Branch name" htmlFor="branch-name" required error={branchErrors.name}>
                <input id="branch-name" type="text" value={branchName} onChange={(e) => setBranchName(e.target.value)} placeholder="e.g., Banani" className={inputClassName(branchErrors.name)} />
              </FormField>
            </div>
            <div className="md:col-span-4">
              <FormField label="Branch code" htmlFor="branch-code" required error={branchErrors.code} hint="Used as the prefix of receipt numbers">
                <input id="branch-code" type="text" inputMode="numeric" maxLength={3} value={branchCode} onChange={(e) => setBranchCode(e.target.value)} placeholder="e.g., 105" className={`${inputClassName(branchErrors.code)} font-mono tabular-nums`} />
              </FormField>
            </div>
            <div className="md:col-span-3 md:pt-[26px]">
              <button type="submit" disabled={creatingBranch} className={`${PRIMARY_BUTTON_CLASSES} w-full`}>
                <MSIcon name="add" className="text-[18px]" />
                {creatingBranch ? 'Creating…' : 'Create branch'}
              </button>
            </div>
          </div>
        </form>
        <DataTable
          columns={branchColumns}
          rows={branches}
          rowKey={(branch) => branch.id}
          emptyTitle="No branches yet"
          emptyDescription="Create the first branch using the form above (code is exactly 3 numeric digits)."
        />
      </section>

      {/* Edit fee modal (reference: modal-edit-fee) */}
      {editingCourse ? (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-on-surface/40 p-4 print:hidden">
          <div
            role="dialog"
            aria-modal="true"
            aria-label={`Edit fee for ${editingCourse.course.name}`}
            className="flex w-full max-w-md flex-col gap-4 rounded-xl border border-outline-variant bg-surface-container-lowest p-6 shadow-xl"
          >
            <div className="flex items-start justify-between gap-4 border-b border-outline-variant/60 pb-4">
              <div className="flex flex-col gap-1">
                <h2 className="font-headline text-headline-md text-on-surface">Edit fee</h2>
                <span className="font-body text-body-sm text-on-surface-variant">{editingCourse.course.name}</span>
              </div>
              <button
                type="button"
                aria-label="Close edit fee"
                onClick={() => setEditingCourse(null)}
                className="inline-flex h-9 w-9 items-center justify-center rounded-lg text-on-surface-variant hover:bg-surface-container-low"
              >
                <MSIcon name="close" className="text-[20px]" />
              </button>
            </div>
            <form onSubmit={(event) => void handleEditFee(event)} noValidate className="flex flex-col gap-4">
              {editFeeSubmitError ? (
                <p role="alert" className="rounded-lg bg-error-container/40 px-3 py-2 font-body text-body-md text-on-error-container">{editFeeSubmitError}</p>
              ) : null}
              <FormField label="Current fee" htmlFor="edit-fee-current">
                <input
                  id="edit-fee-current"
                  type="text"
                  readOnly
                  value={formatTaka(editingCourse.course.feeAmount)}
                  className="w-full min-h-[40px] cursor-default rounded-lg border border-outline-variant bg-surface-container-low px-4 py-2 text-right font-mono text-mono-md tabular-nums text-on-surface-variant"
                />
              </FormField>
              <FormField label="New fee (৳)" htmlFor="edit-fee-new" required error={editFeeError}>
                <input
                  id="edit-fee-new"
                  type="text"
                  inputMode="numeric"
                  autoFocus
                  value={editFeeValue}
                  onChange={(e) => setEditFeeValue(e.target.value)}
                  placeholder="e.g., 19500"
                  className={`${inputClassName(editFeeError)} text-right font-mono tabular-nums`}
                />
              </FormField>
              <div className="flex items-center gap-2 rounded-lg border border-outline-variant/60 bg-surface-container-low px-4 py-2">
                <MSIcon name="info" className="shrink-0 text-[18px] text-primary" />
                <p className="font-body text-body-sm text-on-surface-variant">
                  Changing this fee will not affect students who are already admitted.
                </p>
              </div>
              <div className="flex items-center justify-end gap-2 border-t border-outline-variant/60 pt-4">
                <button type="button" onClick={() => setEditingCourse(null)} className={SECONDARY_BUTTON_CLASSES}>
                  Cancel
                </button>
                <button type="submit" disabled={savingFee} className={PRIMARY_BUTTON_CLASSES}>
                  {savingFee ? 'Saving…' : 'Save'}
                </button>
              </div>
            </form>
          </div>
        </div>
      ) : null}
    </PageContainer>
  );
}
