interface MSIconProps {
  /** Material Symbols ligature name, e.g. "menu", "person_add". */
  name: string;
  className?: string;
}

/**
 * Material Symbols Outlined icon, exactly as used in the design reference
 * (`<span class="material-symbols-outlined">name</span>`). Always decorative:
 * every interactive control keeps a visible/accessible text label.
 */
export function MSIcon({ name, className = '' }: MSIconProps) {
  return (
    <span aria-hidden="true" className={`material-symbols-outlined ${className}`}>
      {name}
    </span>
  );
}
