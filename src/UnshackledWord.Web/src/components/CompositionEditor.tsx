import { type FormEvent, memo, type ReactNode, useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import type { CompositionKind } from "@/lib/bible/types";
import {
  COMPOSITION_OUTCOMES,
  type CompositionDraft,
  type DraftIssue,
  type DraftPart,
  formAllowed,
  GREEK_PREFIX_FORMS,
  kindsFor,
  newDraftPart,
  type StrongsKeyValue,
  toSaveBody,
  validateDraft,
} from "@/lib/composition/review";
import type {
  CompositionLanguage,
  CompositionOutcome,
  SaveCompositionBody,
} from "@/lib/composition/reviewApi";
import { Button } from "./Button";
import { Select } from "./Select";
import { StrongsKeyPicker } from "./StrongsKeyPicker";
import { Switch } from "./Switch";
import { TextField } from "./TextField";

interface CompositionPartRowProps {
  part: DraftPart;
  index: number;
  count: number;
  /** Language of the word. */
  language: CompositionLanguage;
  /** The word's own key, which no part may name. */
  strongs: string;
  onChange: (index: number, part: DraftPart) => void;
  onMove: (index: number, direction: -1 | 1) => void;
  onRemove: (index: number) => void;
}

/** One part of the editor; memoized, so editing a part re-renders only its row. */
const CompositionPartRow = memo(function CompositionPartRow({
  part,
  index,
  count,
  language,
  strongs,
  onChange,
  onMove,
  onRemove,
}: CompositionPartRowProps) {
  const { t } = useTranslation();
  const n = index + 1;
  const canForm = formAllowed(language, part.kind);
  const set = (changes: Partial<DraftPart>) => onChange(index, { ...part, ...changes });
  const kindOptions = kindsFor(language).map((kind) => ({
    value: kind,
    label: t(`bible.strongs.composedOf.kind.${kind}`),
  }));
  const pickerLanguages: readonly ("G" | "H")[] | undefined =
    part.kind === "borrowedFrom" ? undefined : language === "greek" ? ["G"] : ["H"];

  let target: ReactNode;
  if (part.mode === "form" && canForm) {
    target =
      language === "greek" ? (
        <Select
          size="sm"
          label={t("composition.editor.prefixForm", { n })}
          value={part.form}
          onChange={(form) => set({ form })}
          options={[
            { value: "", label: t("composition.editor.choose") },
            ...GREEK_PREFIX_FORMS.map((form) => ({ value: form, label: form })),
          ]}
        />
      ) : (
        <TextField
          size="sm"
          label={t("composition.editor.rootLetters", { n })}
          value={part.form}
          dir="rtl"
          lang="he"
          required={false}
          placeholder="בנה"
          onChange={(form) => set({ form })}
        />
      );
  } else {
    target = (
      <StrongsKeyPicker
        label={t("composition.editor.entry", { n })}
        value={part.key}
        languages={pickerLanguages}
        excludeKey={strongs}
        onChange={(key: StrongsKeyValue | null) => set({ key })}
      />
    );
  }

  return (
    <li className="grid gap-2 py-3" data-testid="composition-part-row">
      <div className="flex flex-wrap items-end gap-3">
        <span className="font-semibold text-fg-muted">{n}</span>
        <Select
          size="sm"
          label={t("composition.editor.kind", { n })}
          value={part.kind}
          onChange={(kind) => {
            const next = kind as CompositionKind;
            set({ kind: next, mode: formAllowed(language, next) ? part.mode : "key" });
          }}
          options={kindOptions}
        />
        {canForm ? (
          <fieldset className="flex gap-1">
            <legend className="sr-only">{t("composition.editor.modeLabel", { n })}</legend>
            <Button
              size="sm"
              variant="secondary"
              aria-pressed={part.mode === "key"}
              onClick={() => set({ mode: "key" })}
            >
              {t("composition.editor.modeKey")}
            </Button>
            <Button
              size="sm"
              variant="secondary"
              aria-pressed={part.mode === "form"}
              onClick={() => set({ mode: "form" })}
            >
              {t("composition.editor.modeForm")}
            </Button>
          </fieldset>
        ) : null}
      </div>
      {target}
      <div className="flex flex-wrap items-center gap-2">
        <Switch checked={part.hedged} onCheckedChange={(hedged) => set({ hedged })}>
          {t("composition.editor.hedged")}
        </Switch>
        <span className="ms-auto flex gap-1">
          <Button
            size="sm"
            variant="ghost"
            disabled={index === 0}
            aria-label={t("composition.editor.up", { n })}
            onClick={() => onMove(index, -1)}
          >
            <span aria-hidden="true">↑</span>
          </Button>
          <Button
            size="sm"
            variant="ghost"
            disabled={index === count - 1}
            aria-label={t("composition.editor.down", { n })}
            onClick={() => onMove(index, 1)}
          >
            <span aria-hidden="true">↓</span>
          </Button>
          <Button
            size="sm"
            variant="ghost"
            aria-label={t("composition.editor.remove", { n })}
            onClick={() => onRemove(index)}
          >
            <span aria-hidden="true">✕</span>
          </Button>
        </span>
      </div>
    </li>
  );
});

export interface CompositionEditorProps {
  /** The word's key (`G1922`). */
  strongs: string;
  language: CompositionLanguage;
  /** Start values: the proposal or the confirmed set (`draftFromSet`). */
  initial: CompositionDraft;
  saving?: boolean;
  /** Messages of the server (validator rules, cycle) after a refused save. */
  errors?: readonly string[];
  onSave: (body: SaveCompositionBody) => void;
  onCancel: () => void;
}

/**
 * Inline editor of the word composition on the Strong's page (roadmap 0034.13f): outcome, the parts in reading
 * order (kind, entry search or a form from the prefix table / Hebrew root letters, "wahrscheinlich", up, down,
 * remove), add a part, save as a manual set. The rules the editor can check are shown before saving; the
 * server's answer (e.g. a cycle) comes in through `errors`.
 */
export function CompositionEditor({
  strongs,
  language,
  initial,
  saving = false,
  errors = [],
  onSave,
  onCancel,
}: CompositionEditorProps) {
  const { t } = useTranslation();
  const [outcome, setOutcome] = useState<CompositionOutcome>(initial.outcome);
  const [parts, setParts] = useState<DraftPart[]>(initial.parts);
  const [issues, setIssues] = useState<DraftIssue[]>([]);

  const changePart = useCallback((index: number, part: DraftPart) => {
    setParts((all) => all.map((p, i) => (i === index ? part : p)));
  }, []);
  const movePart = useCallback((index: number, direction: -1 | 1) => {
    setParts((all) => {
      const target = index + direction;
      if (target < 0 || target >= all.length) return all;
      const next = [...all];
      const moved = next[index];
      const other = next[target];
      if (!moved || !other) return all;
      next[index] = other;
      next[target] = moved;
      return next;
    });
  }, []);
  const removePart = useCallback((index: number) => {
    setParts((all) => all.filter((_, i) => i !== index));
  }, []);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const draft = { outcome, parts };
    const found = validateDraft(draft, strongs, language);
    setIssues(found);
    if (found.length === 0) onSave(toSaveBody(draft));
  };

  const messages = [
    ...issues.map((issue) => t(`composition.editor.issues.${issue.code}`, { n: issue.part ?? 0 })),
    ...errors,
  ];

  return (
    <form
      className="grid gap-3 rounded-md border border-border p-3"
      aria-label={t("composition.editor.label")}
      onSubmit={submit}
      noValidate
    >
      <Select
        label={t("composition.editor.outcome")}
        value={outcome}
        onChange={(value) => {
          const next = value as CompositionOutcome;
          setOutcome(next);
          if (next === "links" && parts.length === 0) setParts([newDraftPart(language)]);
        }}
        options={COMPOSITION_OUTCOMES.map((o) => ({
          value: o,
          label: t(`composition.outcome.${o}`),
        }))}
      />
      {outcome === "links" ? (
        <fieldset className="grid gap-1">
          <legend className="text-sm font-medium">{t("composition.editor.parts")}</legend>
          <ol className="divide-y divide-border">
            {parts.map((part, index) => (
              <CompositionPartRow
                key={part.id}
                part={part}
                index={index}
                count={parts.length}
                language={language}
                strongs={strongs}
                onChange={changePart}
                onMove={movePart}
                onRemove={removePart}
              />
            ))}
          </ol>
          <div>
            <Button
              size="sm"
              variant="ghost"
              onClick={() => setParts((all) => [...all, newDraftPart(language)])}
            >
              {t("composition.editor.add")}
            </Button>
          </div>
        </fieldset>
      ) : (
        <p className="text-sm text-fg-muted">
          {t("composition.editor.noParts", {
            outcome: t(`composition.outcome.${outcome}`),
            line: t(`bible.strongs.composedOf.${outcome}`),
          })}
        </p>
      )}
      {messages.length > 0 ? (
        <div role="alert" className="rounded-md border border-sev-error p-3 text-sm">
          <p className="font-semibold">{t("composition.editor.notSaved")}</p>
          <ul className="list-disc ps-5">
            {messages.map((message) => (
              <li key={message}>{message}</li>
            ))}
          </ul>
        </div>
      ) : null}
      <p className="text-xs text-fg-muted">{t("composition.editor.saveHint")}</p>
      <div className="flex flex-wrap gap-2">
        <Button type="submit" disabled={saving}>
          {saving ? t("composition.editor.saving") : t("composition.editor.save")}
        </Button>
        <Button variant="secondary" disabled={saving} onClick={onCancel}>
          {t("composition.editor.cancel")}
        </Button>
      </div>
    </form>
  );
}
