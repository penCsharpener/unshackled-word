import { memo, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { StatusBadge, type StatusTone } from "@/components/StatusBadge";
import { TextField } from "@/components/TextField";
import {
  type FormGlossAction,
  type FormGlossRow,
  type FormGlossStatus,
  glossRowKey,
} from "@/lib/formGlosses/api";

const STATUS_TONE: Record<FormGlossStatus, StatusTone> = {
  proposed: "info",
  confirmed: "ok",
  rejected: "error",
};

interface RowProps {
  row: FormGlossRow;
  active: boolean;
  editing: boolean;
  pending: boolean;
  onSelect: (key: string) => void;
  onAct: (row: FormGlossRow, action: FormGlossAction, gloss?: string) => void;
  onEdit: (key: string | null) => void;
}

/**
 * One gloss of the review list. Memoized: a row re-renders only when its own data or its active / editing / pending flag changes.
 * The draft of an edit lives here, so typing re-renders nothing else.
 */
export const FormGlossReviewRow = memo(function FormGlossReviewRow({
  row,
  active,
  editing,
  pending,
  onSelect,
  onAct,
  onEdit,
}: RowProps) {
  const { t } = useTranslation();
  const key = glossRowKey(row);
  const element = useRef<HTMLLIElement>(null);
  const [draft, setDraft] = useState(row.gloss);
  const editInput = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (active) element.current?.scrollIntoView?.({ block: "nearest" });
  }, [active]);

  useEffect(() => {
    if (!editing) return;
    setDraft(row.gloss);
    editInput.current?.focus();
  }, [editing, row.gloss]);

  function save() {
    const text = draft.trim();
    if (text === "") return;
    onAct(row, text === row.gloss ? "confirm" : "edit", text === row.gloss ? undefined : text);
  }

  return (
    // biome-ignore lint/a11y/useKeyWithClickEvents: keys are handled by the list (j/k, Enter, e, r); a click only selects the row
    <li
      ref={element}
      id={`form-gloss-${key}`}
      data-testid="form-gloss-row"
      data-active={active || undefined}
      aria-current={active || undefined}
      onClick={() => onSelect(key)}
      className={`grid gap-2 border-b border-border/50 p-2 md:grid-cols-3 ${active ? "bg-surface-muted outline-2 -outline-offset-2 outline-accent" : ""}`}
    >
      <div className="grid gap-0.5 text-sm">
        <span className="font-medium">
          {row.lemma ? `${row.lemmaKey.split(" ")[0]} ${row.lemma}` : row.lemmaKey}
        </span>
        <span className="text-fg-muted">
          {row.label || row.code}
          {row.suffix ? ` · ${row.suffix}` : ""}
        </span>
        <span className="text-fg-muted">
          <span lang={row.lemmaKey.startsWith("G") ? "grc" : "he"}>{row.example}</span>
          {row.example ? " · " : ""}
          <span className="font-mono">{row.code}</span>
        </span>
      </div>
      <div className="grid content-start gap-1">
        {editing ? (
          <TextField
            size="sm"
            required={false}
            labelHidden
            label={t("formGlosses.review.editLabel")}
            value={draft}
            onChange={setDraft}
            maxLength={200}
            inputRef={editInput}
            disabled={pending}
            onKeyDown={(event) => {
              if (event.key === "Enter") {
                event.preventDefault();
                save();
              } else if (event.key === "Escape") {
                event.preventDefault();
                onEdit(null);
              }
            }}
          />
        ) : (
          <span lang="de">{row.gloss}</span>
        )}
        <div className="flex flex-wrap items-center gap-2 text-xs text-fg-muted">
          <StatusBadge tone={STATUS_TONE[row.status]}>
            {t(`formGlosses.review.statuses.${row.status}`)}
          </StatusBadge>
          <span>{t(`formGlosses.review.sources.${row.source}`)}</span>
        </div>
      </div>
      <div className="flex flex-wrap items-start gap-2">
        {editing ? (
          <>
            <Button size="sm" variant="primary" disabled={pending} onClick={save}>
              {t("formGlosses.review.save")}
            </Button>
            <Button size="sm" disabled={pending} onClick={() => onEdit(null)}>
              {t("formGlosses.review.cancel")}
            </Button>
          </>
        ) : (
          <>
            <Button
              size="sm"
              variant={row.status === "confirmed" ? "secondary" : "primary"}
              disabled={pending || row.status === "confirmed"}
              onClick={() => onAct(row, "confirm")}
            >
              {t("formGlosses.review.confirm")}
            </Button>
            <Button size="sm" disabled={pending} onClick={() => onEdit(key)}>
              {t("formGlosses.review.edit")}
            </Button>
            <Button
              size="sm"
              disabled={pending || row.status === "rejected"}
              onClick={() => onAct(row, "reject")}
            >
              {t("formGlosses.review.reject")}
            </Button>
          </>
        )}
      </div>
    </li>
  );
});
