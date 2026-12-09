import type { ReactNode } from 'react';

interface FormFieldProps {
  label: string;
  /** Must match the `id` of the control passed as children. */
  htmlFor?: string;
  required?: boolean;
  /** Validation message; rendered below the control in error red. */
  error?: string;
  hint?: string;
  children: ReactNode;
}

/**
 * Labelled form field wrapper (label above the field, per the guideline).
 * The control itself is passed as children, e.g.:
 *
 *   <FormField label="Full name" htmlFor="fullName" required error={errors.fullName}>
 *     <input id="fullName" className={inputClassName(errors.fullName)} ... />
 *   </FormField>
 */
export function FormField({ label, htmlFor, required = false, error, hint, children }: FormFieldProps) {
  return (
    <div className="flex flex-col gap-1">
      <label htmlFor={htmlFor} className="font-label text-label-md text-on-surface">
        {label}
        {required ? (
          <span className="ml-1 text-error" aria-hidden="true">
            *
          </span>
        ) : null}
      </label>
      {children}
      {error ? (
        <p role="alert" className="font-body text-body-sm text-error">
          {error}
        </p>
      ) : hint ? (
        <p className="font-body text-body-sm text-on-surface-variant">{hint}</p>
      ) : null}
    </div>
  );
}
