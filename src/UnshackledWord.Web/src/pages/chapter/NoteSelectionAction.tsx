import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import type { NoteTarget } from "@/lib/notes/api";

export interface NoteSelectionActionProps {
  /** what the selected words make a note on */
  target: NoteTarget;
  /** an own drifted note is being re-anchored: the action moves it here */
  reanchoring: boolean;
  /** touch: the first word is marked, the last one is still to be tapped */
  pending: boolean;
  onAct: (target: NoteTarget) => void;
  onCancel: () => void;
  /** more actions on the selection, beside the note */
  extra?: ReactNode;
}

/** Action under the last selected word (roadmap 0023.2f): "Notiz zu …" / "Hierher verschieben" and a cancel ×. */
export function NoteSelectionAction({
  target,
  reanchoring,
  pending,
  onAct,
  onCancel,
  extra,
}: NoteSelectionActionProps) {
  const { t } = useTranslation();
  return (
    <span data-note-selection="" className="relative">
      <span className="absolute start-0 top-full z-20 mt-1 flex has-aria-expanded:z-40 items-center gap-1 whitespace-nowrap rounded-md border border-border bg-surface p-1 font-sans text-sm leading-normal shadow-lg">
        <Button variant="primary" size="sm" onClick={() => onAct(target)}>
          {reanchoring
            ? t("notes.reanchorHere")
            : target.kind === "verses"
              ? t("notes.selectionVerses", { from: target.verse, to: target.endVerse })
              : target.kind === "verse"
                ? t("notes.selectionVerse", { verse: target.verse })
                : t("notes.selectionWords")}
        </Button>
        {extra}
        {pending && (
          <span className="px-1 text-xs text-fg-muted">{t("notes.selectionPending")}</span>
        )}
        <Button
          variant="ghost"
          size="sm"
          aria-label={t("notes.selectionCancel")}
          title={t("notes.selectionCancel")}
          onClick={onCancel}
        >
          <span aria-hidden="true">×</span>
        </Button>
      </span>
    </span>
  );
}
