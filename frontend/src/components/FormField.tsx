import type { ReactNode } from 'react';

interface FormFieldProps {
  label: string;
  /** Must match the `id` of the control passed as children. */
  htmlFor?: string;
  required?: boolean;
  /** Validation message; rendered below the control with error styling. */
  error?: string;
  hint?: string;
  children: ReactNode;
}

/**
 * Labelled form field wrapper with hint/error rendering.
 * The control itself is passed as children, e.g.:
 *
 *   <FormField label="Full name" htmlFor="fullName" required error={errors.fullName}>
 *     <input id="fullName" className={inputClassName(errors.fullName)} ... />
 *   </FormField>
 */
export function FormField({ label, htmlFor, required = false, error, hint, children }: FormFieldProps) {
  return (
    <div>
      <label
        htmlFor={htmlFor}
        className="mb-1.5 block text-sm font-medium text-slate-700"
      >
        {label}
        {required ? (
          <span className="ml-1 text-rose-500" aria-hidden="true">
            *
          </span>
        ) : null}
      </label>
      {children}
      {error ? (
        <p role="alert" className="mt-1.5 text-sm text-rose-600">
          {error}
        </p>
      ) : hint ? (
        <p className="mt-1.5 text-xs text-slate-500">{hint}</p>
      ) : null}
    </div>
  );
}

