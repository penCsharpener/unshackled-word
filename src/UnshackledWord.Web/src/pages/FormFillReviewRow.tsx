import { memo, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { StatusBadge, type StatusTone } from "@/components/StatusBadge";
import { TextField } from "@/components/TextField";
import {
  type FormFillAction,
  type FormFillRow,
  type FormFillStatus,
  formFillRowKey,
} from "@/lib/formFill/api";

const STATUS_TONE: Record<FormFillStatus, StatusTone> = {
  proposed: "info",
  confirmed: "ok",
  rejected: "error",
};

interface RowProps {
  row: FormFillRow;
  active: boolean;
  editing: boolean;
  pending: boolean;
  onSelect: (key: string) => void;
  onAct: (row: FormFillRow, action: FormFillAction, form?: string) => void;
  onEdit: (key: string | null) => void;
}

/**
 * One proposed form of the review list: lemma, slot label and code, the proposed form and the attested forms of the same table for comparison.
 * Memoized: a row re-renders only when its own data or its active / editing / pending flag changes. The draft of an edit lives here, so typing
 * re-renders nothing else.
 */
export const FormFillReviewRow = memo(function FormFillReviewRow({
  row,
  active,
  editing,
  pending,
  onSelect,
  onAct,
  onEdit,
}: RowProps) {
  const { t } = useTranslation();
  const key = formFillRowKey(row);
  const { addition } = row;
  const status = addition.status ?? "proposed";
  const origin = addition.origin ?? "human";
  const lang = addition.lemmaKey.startsWith("G") ? "grc" : "he";
  const onlyReject = row.attested > 0;
  const element = useRef<HTMLLIElement>(null);
  const [draft, setDraft] = useState(addition.form);
  const editInput = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (active) element.current?.scrollIntoView?.({ block: "nearest" });
  }, [active]);

  useEffect(() => {
    if (!editing) return;
    setDraft(addition.form);
    editInput.current?.focus();
  }, [editing, addition.form]);

  function save() {
    const text = draft.trim();
    if (text === "") return;
    onAct(
      row,
      text === addition.form ? "confirm" : "edit",
      text === addition.form ? undefined : text,
    );
  }

  return (
    // biome-ignore lint/a11y/useKeyWithClickEvents: keys are handled by the list (j/k, Enter, e, r); a click only selects the row
    <li
      ref={element}
      id={`form-fill-${key}`}
      data-testid="form-fill-row"
      data-active={active || undefined}
      aria-current={active || undefined}
      onClick={() => onSelect(key)}
      className={`grid gap-2 border-b border-border/50 p-2 md:grid-cols-3 ${active ? "bg-surface-muted outline-2 -outline-offset-2 outline-accent" : ""}`}
    >
      <div className="grid content-start gap-0.5 text-sm">
        <span className="font-medium">
          {row.lemma ? `${addition.lemmaKey.split(" ")[0]} ${row.lemma}` : addition.lemmaKey}
        </span>
        <span className="text-fg-muted">
          {row.label || addition.code}
          {addition.suffix ? ` · ${addition.suffix}` : ""}
        </span>
        <span className="text-fg-muted">
          <span className="font-mono">{addition.code}</span>
          {row.table ? <span className="font-mono"> · {row.table}</span> : null}
        </span>
        <div className="grid gap-0.5 text-xs text-fg-muted" data-testid="form-fill-neighbours">
          <span>{t("formFill.review.neighbours")}</span>
          {row.neighbours && row.neighbours.length > 0 ? (
            <ul className="grid gap-0.5">
              {row.neighbours.map((neighbour) => (
                <li key={`${neighbour.code}|${neighbour.form}`}>
                  <span lang={lang}>{neighbour.form}</span>
                  {" · "}
                  <span className="font-mono">{neighbour.code}</span>
                </li>
              ))}
            </ul>
          ) : (
            <span>{t("formFill.review.noNeighbours")}</span>
          )}
        </div>
      </div>
      <div className="grid content-start gap-1">
        {editing ? (
          <TextField
            size="sm"
            required={false}
            labelHidden
            label={t("formFill.review.editLabel")}
            value={draft}
            onChange={setDraft}
            maxLength={100}
            inputRef={editInput}
            disabled={pending}
            lang={lang}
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
          <span lang={lang} className="text-lg">
            {addition.form}
          </span>
        )}
        <div className="flex flex-wrap items-center gap-2 text-xs text-fg-muted">
          <StatusBadge tone={STATUS_TONE[status]}>
            {t(`formFill.review.statuses.${status}`)}
          </StatusBadge>
          <span>{t(`formFill.review.origins.${origin}`)}</span>
        </div>
        {onlyReject ? (
          <span className="text-xs text-fg-muted">
            {t("formFill.review.attested", { count: row.attested })}
          </span>
        ) : null}
      </div>
      <div className="flex flex-wrap items-start gap-2">
        {editing ? (
          <>
            <Button size="sm" variant="primary" disabled={pending} onClick={save}>
              {t("formFill.review.save")}
            </Button>
            <Button size="sm" disabled={pending} onClick={() => onEdit(null)}>
              {t("formFill.review.cancel")}
            </Button>
          </>
        ) : (
          <>
            <Button
              size="sm"
              variant={status === "confirmed" ? "secondary" : "primary"}
              disabled={pending || status === "confirmed" || onlyReject}
              onClick={() => onAct(row, "confirm")}
            >
              {t("formFill.review.confirm")}
            </Button>
            <Button size="sm" disabled={pending || onlyReject} onClick={() => onEdit(key)}>
              {t("formFill.review.edit")}
            </Button>
            <Button
              size="sm"
              disabled={pending || status === "rejected"}
              onClick={() => onAct(row, "reject")}
            >
              {t("formFill.review.reject")}
            </Button>
          </>
        )}
      </div>
    </li>
  );
});
