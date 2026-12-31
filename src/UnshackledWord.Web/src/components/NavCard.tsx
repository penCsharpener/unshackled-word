import { memo, useId } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";

export interface NavCardProps {
  to: string;
  label: string;
  /** One line of explanation; hidden below 40rem, still the accessible description there. */
  description: string;
  /** Open items behind the link; a zero is muted, `undefined` (none, or not known yet) shows nothing. */
  count?: number;
}

/** Link card of the dashboard. The accessible name is the label plus "N offen" when there is a count. */
export const NavCard = memo(function NavCard({ to, label, description, count }: NavCardProps) {
  const { t, i18n } = useTranslation();
  const id = useId();
  const formatted = count?.toLocaleString(i18n.language);
  const open = formatted && t("dashboard.open", { formatted });

  return (
    <Link
      to={to}
      aria-labelledby={open ? `${id}-label ${id}-count` : `${id}-label`}
      aria-describedby={`${id}-description`}
      // on a phone the count stands below the label: beside it a long word like "Druckvorschläge" would be cut in two
      className="flex h-full min-w-0 flex-col items-start gap-1 rounded-lg border border-border bg-surface p-3 hover:bg-surface-muted sm:flex-row sm:justify-between sm:gap-3 sm:px-4"
    >
      <span className="max-w-full min-w-0">
        <span id={`${id}-label`} className="block font-semibold wrap-break-word hyphens-auto">
          {label}
        </span>
        <span id={`${id}-description`} className="hidden text-sm text-fg-muted sm:block">
          {description}
        </span>
      </span>
      {open && (
        <span
          title={open}
          className={`shrink-0 rounded-full px-2 tabular-nums ${count ? "bg-accent font-semibold text-accent-fg" : "text-fg-muted max-sm:px-0"}`}
        >
          <span aria-hidden="true">{formatted}</span>
          <span id={`${id}-count`} className="sr-only">
            {open}
          </span>
        </span>
      )}
    </Link>
  );
});
