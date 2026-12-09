const BASE_CONTROL_CLASSES =
  'w-full rounded-lg border bg-white px-3 py-2 text-sm text-slate-900 shadow-sm placeholder:text-slate-400 focus:outline-none focus:ring-2 disabled:cursor-not-allowed disabled:bg-slate-100 disabled:text-slate-400';

/** Shared text-input/select/textarea styling, with an error variant. */
export function inputClassName(error?: string): string {
  return error
    ? `${BASE_CONTROL_CLASSES} border-rose-400 focus:border-rose-500 focus:ring-rose-500/25`
    : `${BASE_CONTROL_CLASSES} border-slate-300 focus:border-indigo-500 focus:ring-indigo-500/30`;
}
