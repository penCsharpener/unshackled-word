import { useTranslation } from "react-i18next";
import { HeaderMenu } from "./HeaderMenu";

export interface VersionMenuProps {
  /** Levels in the order of the menu: `name` as the API returns it, `code` is the short name below 64rem. */
  levels: { level: number; name: string; code: string }[];
  /** The selected level value (not the index). */
  value: number;
  onChange: (level: number) => void;
}

function Chevron({ className = "" }: { className?: string }) {
  return (
    <svg
      aria-hidden="true"
      viewBox="0 0 24 24"
      className={`size-4 shrink-0 text-fg-muted ${className}`}
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
    >
      <path d="m6 9 6 6 6-6" />
    </svg>
  );
}

/**
 * Header menu of the reading version: one radio entry per level, the current one marked. The trigger shows the
 * name from 64rem and the short name below. Renders nothing with fewer than two levels.
 */
export function VersionMenu({ levels, value, onChange }: VersionMenuProps) {
  const { t } = useTranslation();
  const current = levels.find((l) => l.level === value) ?? levels[0];
  if (levels.length < 2 || !current) return null;
  const label = t("bible.revision.versionMenu", { name: current.name });
  return (
    <HeaderMenu
      label={label}
      triggerClassName="shrink-0 gap-1! whitespace-nowrap max-lg:px-1!"
      trigger={
        <>
          <span className="max-lg:hidden">{current.name}</span>
          <span className="lg:hidden">{current.code}</span>
          <Chevron className="max-lg:hidden" />
        </>
      }
      items={levels.map((l) => ({
        key: String(l.level),
        label: l.name,
        role: "menuitemradio" as const,
        checked: l.level === current.level,
        onSelect: () => {
          if (l.level !== current.level) onChange(l.level);
        },
      }))}
    />
  );
}
