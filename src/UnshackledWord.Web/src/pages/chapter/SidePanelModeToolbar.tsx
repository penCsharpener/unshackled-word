import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { type SidePanelMode, sidePanelModes } from "@/lib/bible/sidePanel";

const ICON_PROPS = {
  viewBox: "0 0 24 24",
  className: "size-5",
  fill: "none",
  stroke: "currentColor",
  strokeWidth: 2,
  strokeLinecap: "round",
  strokeLinejoin: "round",
} as const;

/** Icon of a side panel mode (TSK list, "Αα" for the Grundtext, an arc for Satzbau, "LXX", two circles for similar verses). */
export function ModeIcon({ mode }: { mode: Exclude<SidePanelMode, "off"> }) {
  if (mode === "tsk") {
    return (
      <svg aria-hidden="true" {...ICON_PROPS}>
        <path d="M8 6h13M8 12h13M8 18h13M3 6h.01M3 12h.01M3 18h.01" />
      </svg>
    );
  }
  if (mode === "original") {
    return (
      <span aria-hidden="true" className="font-original text-base leading-none">
        Αα
      </span>
    );
  }
  if (mode === "syntax") {
    // a small arc over two words: dependent and head
    return (
      <svg aria-hidden="true" {...ICON_PROPS}>
        <path d="M5 17V12a7 7 0 0 1 14 0v5" />
        <path d="m16 14 3 3 3-3" />
      </svg>
    );
  }
  if (mode === "lxx") {
    return (
      <span aria-hidden="true" className="text-xs font-semibold leading-none">
        LXX
      </span>
    );
  }
  // two overlapping circles: verses sharing words
  return (
    <svg aria-hidden="true" {...ICON_PROPS}>
      <circle cx="9" cy="12" r="6" />
      <circle cx="15" cy="12" r="6" />
    </svg>
  );
}

export interface SidePanelModeToolbarProps {
  /** shown mode; `off` = no button pressed */
  mode: SidePanelMode;
  /** a button press: the new mode, `off` when the pressed button was the active one */
  onModeChange: (mode: SidePanelMode) => void;
  /** False in New Testament chapters: no LXX button (roadmap 0028.4f). */
  lxxAvailable: boolean;
  /** False where there is no MACULA data: no Satzbau button (roadmap 0033.5f). */
  syntaxAvailable: boolean;
}

/**
 * Mode switch of the side panel under the chapter title: one icon toggle button (`aria-pressed`) per content mode;
 * pressing the active one turns the panel off. Memoised: the page re-renders on every word hover, the props stay the same.
 */
export const SidePanelModeToolbar = memo(function SidePanelModeToolbar({
  mode,
  onModeChange,
  lxxAvailable,
  syntaxAvailable,
}: SidePanelModeToolbarProps) {
  const { t } = useTranslation();
  return (
    <fieldset className="flex gap-1">
      <legend className="sr-only">{t("bible.sidePanel.modeGroup")}</legend>
      {sidePanelModes(lxxAvailable, syntaxAvailable).map((value) =>
        value === "off" ? null : (
          <Button
            key={value}
            variant="secondary"
            size="sm"
            className="min-w-9"
            aria-pressed={mode === value}
            aria-label={t(`bible.sidePanel.mode.${value}`)}
            title={t(`bible.sidePanel.mode.${value}`)}
            onClick={() => onModeChange(mode === value ? "off" : value)}
          >
            <ModeIcon mode={value} />
          </Button>
        ),
      )}
    </fieldset>
  );
});
