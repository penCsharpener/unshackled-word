import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import type { ActiveVerseStore } from "@/lib/bible/activeVerse";
import { NOTE_ADD_ICON_PATHS } from "@/lib/notes/icon";
import type { ChapterReadingStore } from "@/lib/reading/chapterStore";
import { ReadUpToButton } from "./ReadUpToButton";
import { VerseSelectAction } from "./VerseSelect";

const ICON_PROPS = {
  viewBox: "0 0 24 24",
  className: "size-5",
  fill: "none",
  stroke: "currentColor",
  strokeWidth: 2,
  strokeLinecap: "round",
  strokeLinejoin: "round",
} as const;

export interface VerseActionsProps {
  verse: number;
  activeVerse: ActiveVerseStore;
  /** "Vers wählen"; stable */
  onSelect: (verse: number) => void;
  /** the eye panel of this verse is open, showing `view` */
  editing: boolean;
  view: "original" | "align";
  /** the pen (revision panel) is offered; Admin/Maintainer */
  canRevise: boolean;
  revising: boolean;
  /** note action; `extend` = shift-click (range from the last verse note action) */
  onNote: (verse: number, extend: boolean) => void;
  /** eye icon; `direct` = Ctrl/Cmd+click (straight to the mapping) */
  onCycle: (verse: number, trigger: HTMLElement, direct: boolean) => void;
  onRevise: (verse: number, trigger: HTMLElement) => void;
  /** "Sprecher bearbeiten" is offered (roadmap 0041.6f) */
  onSpeakers?: (verse: number, trigger: HTMLElement) => void;
  /** the speaker editor of this verse is open */
  speaking?: boolean;
  /** reading progress is on: offers "Bis hier gelesen" */
  reading?: ChapterReadingStore;
}

/**
 * Icon actions at the end of a verse: choose the verse, new note, eye (original text / mapping) and pen (revision). They
 * show on the active, the hovered and the keyboard-focused verse (`.map-trigger` in `index.css`); their space is reserved.
 */
export function VerseActions({
  verse,
  activeVerse,
  onSelect,
  editing,
  view,
  canRevise,
  revising,
  onNote,
  onCycle,
  onRevise,
  onSpeakers,
  speaking = false,
  reading,
}: VerseActionsProps) {
  const { t } = useTranslation();
  return (
    <>
      {reading && <ReadUpToButton store={reading} verse={verse} />}
      <VerseSelectAction store={activeVerse} verse={verse} onSelect={onSelect} />
      <Button
        variant="ghost"
        size="sm"
        className="map-trigger"
        aria-label={t("notes.addVerse", { verse })}
        title={t("notes.addVerse", { verse })}
        onClick={(e) => onNote(verse, e.shiftKey)}
      >
        <svg aria-hidden="true" {...ICON_PROPS}>
          {NOTE_ADD_ICON_PATHS.map((d) => (
            <path key={d} d={d} />
          ))}
        </svg>
      </Button>
      <Button
        variant="ghost"
        size="sm"
        className="map-trigger"
        aria-expanded={editing}
        aria-controls={editing ? `mapping-v${verse}` : undefined}
        aria-label={t(
          !editing
            ? "bible.mapping.triggerLabel"
            : view === "original"
              ? "bible.mapping.triggerLabelOriginal"
              : "bible.mapping.triggerLabelAlign",
          { verse },
        )}
        onClick={(e) => onCycle(verse, e.currentTarget, e.ctrlKey || e.metaKey)}
      >
        <svg aria-hidden="true" {...ICON_PROPS}>
          <path d="M2 12s3.6-7 10-7 10 7 10 7-3.6 7-10 7S2 12 2 12Z" />
          <circle cx="12" cy="12" r="3" />
        </svg>
      </Button>
      {onSpeakers && (
        <Button
          variant="ghost"
          size="sm"
          className="map-trigger"
          aria-expanded={speaking}
          aria-controls={speaking ? `speakers-v${verse}` : undefined}
          aria-label={t("bible.speakers.edit.action", { verse })}
          title={t("bible.speakers.edit.action", { verse })}
          onClick={(e) => onSpeakers(verse, e.currentTarget)}
        >
          <svg aria-hidden="true" {...ICON_PROPS}>
            <path d="M21 15a2 2 0 0 1-2 2H8l-5 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2Z" />
          </svg>
        </Button>
      )}
      {canRevise && (
        <Button
          variant="ghost"
          size="sm"
          className="map-trigger"
          aria-expanded={revising}
          aria-controls={revising ? `revision-v${verse}` : undefined}
          aria-label={t(
            revising ? "bible.revision.triggerLabelOpen" : "bible.revision.triggerLabel",
            { verse },
          )}
          onClick={(e) => onRevise(verse, e.currentTarget)}
        >
          <svg aria-hidden="true" {...ICON_PROPS}>
            <path d="M12 20h9" />
            <path d="M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4Z" />
          </svg>
        </Button>
      )}
    </>
  );
}
