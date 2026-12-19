import { type FormEvent, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { Select } from "@/components/Select";
import { TextField } from "@/components/TextField";
import { describeApiError } from "@/lib/api";
import {
  buildCode,
  type CodeParts,
  codeFields,
  isCodeShape,
  lettersOf,
  parseCode,
} from "@/lib/grammar/additionCode";
import { codeLabel } from "@/lib/grammar/additionLabel";
import { paradigmLabel } from "@/lib/grammar/paradigm";
import { useReviewGrammarAddition, useSaveGrammarAddition } from "@/lib/grammar/queries";
import type { GrammarAddition } from "@/lib/grammar/types";

export interface AddFormDialogProps {
  lemmaKey: string;
  /** `grc`, `hbo` or `arc`. */
  language: string;
  /** Strong's variants of the group; a choice is shown when there are several. */
  variants: string[];
  /** Variant chip chosen on the page, preselected. */
  variant: string | null;
  /** Code of the clicked "+" cell (fixed); null from "+ Form ergänzen" (built from the dropdowns). */
  fixedCode: string | null;
  /** The addition to change; without it a new form is added. */
  addition?: GrammarAddition;
  onClose: () => void;
  /** Called after a successful save, before `onClose` (the verse panel of the changed form closes). */
  onSaved?: () => void;
}

/**
 * "Form ergänzen" (roadmap 0037.6bf): a maintainer adds a form that the texts do not attest (form, code, source). The code is fixed
 * when the dialog opens from a cell, otherwise built from key dropdowns (or typed) with its German label shown live; the server
 * checks everything again and answers attested or duplicate forms with 409, shown inline.
 */
export function AddFormDialog({
  lemmaKey,
  language,
  variants,
  variant,
  fixedCode,
  addition,
  onClose,
  onSaved,
}: AddFormDialogProps) {
  const { t } = useTranslation();
  const hebrew = language !== "grc";
  const saveAddition = useSaveGrammarAddition(lemmaKey);
  const review = useReviewGrammarAddition(lemmaKey);
  // an AI proposal is changed through the review ("edit" saves it confirmed), everything else through the plain update
  const proposal = addition?.status === "proposed";
  const save = proposal ? review : saveAddition;
  const formRef = useRef<HTMLInputElement>(null);
  const [form, setForm] = useState(addition?.form ?? "");
  const [code, setCode] = useState(addition?.code ?? fixedCode ?? "");
  const [parts, setParts] = useState<CodeParts>(
    () => parseCode(addition?.code ?? "", hebrew) ?? {},
  );
  const [source, setSource] = useState(addition?.source ?? "");
  const [gloss, setGloss] = useState("");
  const [strongs, setStrongs] = useState(addition?.strongs ?? variant ?? variants[0] ?? "");
  const [error, setError] = useState("");
  const fixed = fixedCode !== null && !addition;
  const label = code ? codeLabel(t, code, hebrew) : null;

  const pick = (name: string, letter: string) => {
    const next = { ...parts, [name]: letter };
    // a field that no longer applies (person after choosing the infinitive) is dropped
    const names = new Set(codeFields(next, hebrew).map((field) => field.name));
    for (const key of Object.keys(next)) if (!names.has(key)) delete next[key];
    setParts(next);
    setCode(buildCode(next, hebrew) ?? "");
  };
  const typeCode = (value: string) => {
    setCode(value);
    const parsed = parseCode(value.trim(), hebrew);
    if (parsed) setParts(parsed);
  };

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    const text = form.trim();
    const trimmedCode = code.trim();
    if (!lettersOf(hebrew).test(text)) {
      setError(t(hebrew ? "grammar.add.errors.lettersHebrew" : "grammar.add.errors.lettersGreek"));
      return;
    }
    if (!isCodeShape(trimmedCode, hebrew)) {
      setError(t("grammar.add.errors.code"));
      return;
    }
    setError("");
    try {
      if (proposal && addition) {
        await review.mutateAsync({
          id: addition.id,
          action: "edit",
          strongs: strongs || undefined,
          code: trimmedCode,
          suffix: addition.suffix,
          form: text,
          source: source.trim() || undefined,
        });
      } else {
        await saveAddition.mutateAsync({
          id: addition?.id,
          body: {
            lemmaKey,
            strongs: strongs || undefined,
            code: trimmedCode,
            suffix: addition?.suffix,
            form: text,
            source: source.trim() || undefined,
            gloss: addition ? undefined : gloss.trim() || undefined,
          },
        });
      }
      onSaved?.();
      onClose();
    } catch (failure) {
      setError(describeApiError(failure, t("grammar.add.saveFailed")));
    }
  };

  const fields = fixed ? [] : codeFields(parts, hebrew);
  return (
    <Dialog
      open
      onClose={onClose}
      title={addition ? t("grammar.add.titleEdit") : t("grammar.add.title", { lemma: lemmaKey })}
      description={t("grammar.add.hint")}
      initialFocusRef={formRef}
      dismissible={!save.isPending}
    >
      <form onSubmit={submit} noValidate className="grid gap-3">
        <TextField
          label={t("grammar.add.form")}
          value={form}
          onChange={setForm}
          inputRef={formRef}
          lang={language}
          dir={hebrew ? "rtl" : "ltr"}
          autoComplete="off"
          spellCheck={false}
          className="font-original text-lg"
        />
        {variants.length > 1 ? (
          <Select
            label={t("grammar.add.variant")}
            value={strongs}
            onChange={setStrongs}
            options={variants.map((value) => ({ value, label: value }))}
          />
        ) : null}
        {fields.length > 0 ? (
          <div className="grid grid-cols-2 gap-2 sm:grid-cols-3">
            {fields.map((field) => (
              <Select
                key={field.name}
                label={t(`grammar.add.fields.${field.name}`)}
                value={parts[field.name] ?? ""}
                onChange={(letter) => pick(field.name, letter)}
                options={[
                  { value: "", label: "–" },
                  ...Object.entries(field.values).map(([letter, key]) => ({
                    value: letter,
                    label: paradigmLabel(t, `${field.kind}.${key}`),
                  })),
                ]}
              />
            ))}
          </div>
        ) : null}
        <TextField
          label={t("grammar.add.code")}
          value={code}
          onChange={typeCode}
          readOnly={fixed}
          autoComplete="off"
          spellCheck={false}
        />
        <p aria-live="polite" className="min-h-5 text-sm text-fg-muted">
          {label ?? (code ? t("grammar.add.unknownCode") : "")}
        </p>
        <TextField
          label={t("grammar.add.source")}
          value={source}
          onChange={setSource}
          placeholder={t("grammar.add.sourcePlaceholder")}
          autoComplete="off"
        />
        {addition ? null : (
          <TextField
            label={t("grammar.add.gloss")}
            value={gloss}
            onChange={setGloss}
            placeholder={t("grammar.add.glossPlaceholder")}
            autoComplete="off"
          />
        )}
        <FormError message={error} />
        <div className="flex flex-wrap justify-end gap-2">
          <Button onClick={onClose} disabled={save.isPending}>
            {t("grammar.add.cancel")}
          </Button>
          <Button type="submit" variant="primary" disabled={save.isPending}>
            {t("grammar.add.save")}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}
