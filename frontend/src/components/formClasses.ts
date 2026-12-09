const BASE_CONTROL_CLASSES =
  'w-full min-h-[40px] rounded-lg border bg-surface-container-lowest px-4 py-2 font-body text-body-md text-on-surface placeholder:text-outline focus:outline-none focus:ring-2 disabled:cursor-not-allowed disabled:bg-surface-container-low disabled:text-on-surface-variant disabled:opacity-60';

/** Shared text-input/select/textarea styling (reference input-field), with an error variant. */
export function inputClassName(error?: string): string {
  return error
    ? `${BASE_CONTROL_CLASSES} border-error focus:border-error focus:ring-error/20`
    : `${BASE_CONTROL_CLASSES} border-outline-variant focus:border-primary focus:ring-primary/20`;
}

/** Primary action button (reference button-primary). */
export const PRIMARY_BUTTON_CLASSES =
  'inline-flex min-h-[40px] items-center justify-center gap-2 rounded-lg bg-primary px-6 py-2 font-label text-label-lg text-on-primary transition-colors duration-100 hover:bg-primary-container disabled:cursor-not-allowed disabled:opacity-60';

/** Neutral/secondary button (reference bordered button). */
export const SECONDARY_BUTTON_CLASSES =
  'inline-flex min-h-[40px] items-center justify-center gap-2 rounded-lg border border-outline-variant bg-surface-container-lowest px-4 py-2 font-label text-label-lg text-on-surface transition-colors duration-100 hover:bg-surface-container-low disabled:cursor-not-allowed disabled:opacity-60';

/** Destructive button (reference error button, e.g. Confirm reversal). */
export const DESTRUCTIVE_BUTTON_CLASSES =
  'inline-flex min-h-[40px] items-center justify-center gap-2 rounded-lg bg-error px-6 py-2 font-label text-label-lg text-on-error transition-colors duration-100 hover:bg-on-error-container disabled:cursor-not-allowed disabled:opacity-60';
