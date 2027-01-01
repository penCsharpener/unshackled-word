import { useMutation, useQueryClient } from "@tanstack/react-query";
import { type FormEvent, useCallback, useEffect, useId, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { IsbnFields, type IsbnRefusal } from "@/components/IsbnFields";
import { Select } from "@/components/Select";
import { Switch } from "@/components/Switch";
import { TextField, type TextFieldProps } from "@/components/TextField";
import { useToast } from "@/components/Toast";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import { printLayoutApi, printLayoutKeys, printLayoutProblem } from "@/lib/printLayouts/api";
import {
  draftFrom,
  isbnRow,
  newDraft,
  type PrintLayoutDraft,
  type ProblemField,
  problemField,
  problemRow,
  toRequest,
} from "@/lib/printLayouts/form";
import {
  BOOK_STARTS,
  type BookStart,
  PRINT_LAYOUT_LIMITS,
  type PrintLayout,
} from "@/lib/printLayouts/types";
import { ColumnWidthPreview } from "./ColumnWidthPreview";
import { DeleteLayout } from "./DeleteLayout";
import { saveErrorMessage } from "./messages";
import { VerseChaptersField } from "./VerseChaptersField";

type Failure = { error: unknown; field: ProblemField };

/**
 * Creates an edition (no `layout`) or changes and deletes one. The API's refusals stand at their field until that field is
 * changed; focus moves to it.
 */
export function PrintLayoutForm({ layout }: { layout?: PrintLayout }) {
  const { t, i18n } = useTranslation();
  const { user } = useAuth();
  const maintainer = hasWriteRole(user);
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const toast = useToast();
  const form = useRef<HTMLFormElement>(null);
  const [draft, setDraft] = useState<PrintLayoutDraft>(() =>
    layout ? draftFrom(layout, i18n.language) : newDraft(i18n.language),
  );
  const [failure, setFailure] = useState<Failure | null>(null);

  const save = useMutation({
    mutationFn: (value: PrintLayoutDraft) =>
      layout
        ? printLayoutApi.update(layout.id, toRequest(value))
        : printLayoutApi.create(toRequest(value)),
    onSuccess: (saved) => {
      queryClient.setQueryData(printLayoutKeys.detail(saved.id, user?.userId ?? null), saved);
      void queryClient.invalidateQueries({ queryKey: ["printLayouts", "list"] });
      toast.show(
        t(
          layout
            ? "printLayouts.saved"
            : saved.state === "proposed"
              ? "printLayouts.proposed"
              : "printLayouts.created",
          { name: saved.name },
        ),
      );
      if (layout) setDraft(draftFrom(saved, i18n.language));
      else navigate(`/print-layouts/${saved.id}`, { replace: true });
    },
    onError: (error) => {
      const problem = printLayoutProblem(error);
      setFailure({ error, field: problem ? problemField(problem.code) : "form" });
    },
  });

  useEffect(() => {
    if (failure) form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
  }, [failure]);

  const clear = useCallback((field: ProblemField) => {
    setFailure((current) => (current?.field === field ? null : current));
  }, []);
  const set = <K extends keyof PrintLayoutDraft>(
    key: K,
    value: PrintLayoutDraft[K],
    field?: ProblemField,
  ) => {
    setDraft((current) => ({ ...current, [key]: value }));
    if (field) clear(field);
  };
  const changeIsbn = useCallback(
    (key: number, value: string) => {
      setDraft((current) => ({
        ...current,
        isbns: current.isbns.map((row) => (row.key === key ? { ...row, value } : row)),
      }));
      clear("isbns");
    },
    [clear],
  );
  const removeIsbn = useCallback(
    (key: number) => {
      setDraft((current) => ({
        ...current,
        isbns: current.isbns.filter((row) => row.key !== key),
      }));
      clear("isbns");
    },
    [clear],
  );
  const addIsbn = () => set("isbns", [...draft.isbns, isbnRow()]);

  const problem = failure ? printLayoutProblem(failure.error) : undefined;
  const message = failure
    ? saveErrorMessage(t, failure.error, problem, "printLayouts.saveFailed")
    : "";
  const at = (field: ProblemField) => (failure?.field === field ? message : "");
  const refusedKey = problem ? problemRow(problem, draft.isbns) : undefined;
  const refusals = new Map<number, IsbnRefusal>();
  if (refusedKey !== undefined) {
    const other = problem?.printLayoutId;
    refusals.set(refusedKey, {
      message,
      link:
        other === undefined
          ? undefined
          : {
              to: `/print-layouts/${other}`,
              label: t("printLayouts.openOther", { name: problem?.printLayoutName }),
            },
    });
  }

  const submit = (event: FormEvent) => {
    event.preventDefault();
    setFailure(null);
    save.mutate(draft);
  };

  return (
    <form ref={form} noValidate onSubmit={submit} className="flex flex-col gap-4">
      <Field
        label={t("printLayouts.fields.name")}
        value={draft.name}
        onChange={(value) => set("name", value, "name")}
        maxLength={PRINT_LAYOUT_LIMITS.nameLength}
        help={t("printLayouts.help.name")}
        error={at("name")}
      />
      <IsbnFields
        legend={t("printLayouts.fields.isbns")}
        help={t("printLayouts.help.isbns")}
        max={PRINT_LAYOUT_LIMITS.isbns}
        rows={draft.isbns}
        refusals={refusals}
        error={refusals.size > 0 ? "" : at("isbns")}
        onChange={changeIsbn}
        onAdd={addIsbn}
        onRemove={removeIsbn}
      />
      <div className="flex flex-col gap-1">
        <div className="grid gap-4 md:grid-cols-2">
          <Field
            type="number"
            label={t("printLayouts.fields.firstPage")}
            value={draft.firstPage}
            onChange={(value) => set("firstPage", value, "pages")}
            help={t("printLayouts.help.firstPage")}
            invalid={!!at("pages")}
          />
          <Field
            type="number"
            label={t("printLayouts.fields.lastPage")}
            value={draft.lastPage}
            onChange={(value) => set("lastPage", value, "pages")}
            help={t("printLayouts.help.lastPage")}
            invalid={!!at("pages")}
          />
        </div>
        <FormError message={at("pages")} />
      </div>
      <Choice
        label={t("printLayouts.fields.columnsPerPage")}
        value={draft.columnsPerPage}
        onChange={(value) => set("columnsPerPage", value, "columnsPerPage")}
        options={["1", "2"].map((value) => ({ value, label: value }))}
        error={at("columnsPerPage")}
      />
      <div className="grid gap-4 md:grid-cols-2">
        <Field
          type="number"
          label={t("printLayouts.fields.linesPerColumn")}
          value={draft.linesPerColumn}
          onChange={(value) => set("linesPerColumn", value, "linesPerColumn")}
          help={t("printLayouts.help.linesPerColumn", PRINT_LAYOUT_LIMITS)}
          error={at("linesPerColumn")}
        />
        <Field
          inputMode="decimal"
          label={t("printLayouts.fields.columnWidth")}
          value={draft.columnWidth}
          onChange={(value) => set("columnWidth", value, "columnWidth")}
          help={t("printLayouts.help.columnWidth", PRINT_LAYOUT_LIMITS)}
          error={at("columnWidth")}
        />
      </div>
      <ColumnWidthPreview
        columnWidth={toRequest(draft).columnWidthEm}
        versePerLine={draft.versePerLine}
        versePerLineChapters={draft.versePerLineChapters}
        chapterInMargin={draft.chapterInMargin}
      />
      <Toggle
        label={t("printLayouts.fields.versePerLine")}
        checked={draft.versePerLine}
        onCheckedChange={(value) => set("versePerLine", value)}
        help={t("printLayouts.help.versePerLine")}
      />
      {!draft.versePerLine && (
        <VerseChaptersField
          value={draft.versePerLineChapters}
          onChange={(value) => set("versePerLineChapters", value, "verseChapters")}
          error={at("verseChapters")}
        />
      )}
      <Toggle
        label={t("printLayouts.fields.chapterInMargin")}
        checked={draft.chapterInMargin}
        onCheckedChange={(value) => set("chapterInMargin", value)}
        help={t("printLayouts.help.chapterInMargin")}
      />
      <Toggle
        label={t("printLayouts.fields.indentParagraphs")}
        checked={draft.indentParagraphs}
        onCheckedChange={(value) => set("indentParagraphs", value)}
        help={t("printLayouts.help.indentParagraphs")}
      />
      <Choice
        label={t("printLayouts.fields.bookStart")}
        value={draft.bookStart}
        onChange={(value) => set("bookStart", value as BookStart, "bookStart")}
        options={BOOK_STARTS.map((value) => ({
          value,
          label: t(`printLayouts.bookStarts.${value}`),
        }))}
        help={t("printLayouts.help.bookStart")}
        error={at("bookStart")}
      />
      <Toggle
        label={t("printLayouts.fields.evenPagesLeft")}
        checked={draft.evenPagesLeft}
        onCheckedChange={(value) => set("evenPagesLeft", value)}
        help={t("printLayouts.help.evenPagesLeft")}
      />
      <Toggle
        label={t("printLayouts.fields.openEstimatedPages")}
        checked={draft.openEstimatedPages}
        onCheckedChange={(value) => set("openEstimatedPages", value)}
        help={t("printLayouts.help.openEstimatedPages")}
      />
      <div className="flex flex-col gap-1 text-sm text-fg-muted">
        {!layout && (
          <p>{t(maintainer ? "printLayouts.willBeActive" : "printLayouts.willBeProposed")}</p>
        )}
        <p>{t("printLayouts.ownCopy")}</p>
      </div>
      <FormError message={at("form")} />
      <div className="flex flex-wrap gap-3">
        <Button type="submit" variant="primary" disabled={save.isPending}>
          {t(
            layout
              ? "printLayouts.save"
              : maintainer
                ? "printLayouts.create"
                : "printLayouts.propose",
          )}
        </Button>
        {layout && <DeleteLayout layout={layout} />}
      </div>
    </form>
  );
}

/** A text field with its hint and error below, both announced with the field. */
function Field({
  help,
  error = "",
  invalid,
  ...props
}: Omit<TextFieldProps, "size"> & { help: string; error?: string }) {
  const id = useId();
  return (
    <div className="flex min-w-0 flex-col gap-1">
      <TextField
        required={false}
        size="sm"
        invalid={invalid || !!error}
        aria-describedby={id}
        {...props}
      />
      <div id={id} className="flex flex-col gap-1 text-sm">
        <p className="text-fg-muted">{help}</p>
        <FormError message={error} />
      </div>
    </div>
  );
}

function Choice({
  help,
  error,
  ...props
}: Pick<Parameters<typeof Select>[0], "label" | "value" | "onChange" | "options"> & {
  help?: string;
  error: string;
}) {
  const id = useId();
  return (
    <div className="flex flex-col gap-1">
      <Select invalid={!!error} describedBy={id} {...props} />
      <div id={id} className="flex flex-col gap-1 text-sm">
        {help && <p className="text-fg-muted">{help}</p>}
        <FormError message={error} />
      </div>
    </div>
  );
}

function Toggle({
  label,
  help,
  checked,
  onCheckedChange,
}: {
  label: string;
  help: string;
  checked: boolean;
  onCheckedChange: (checked: boolean) => void;
}) {
  const id = useId();
  return (
    <div className="flex flex-col items-start gap-1 text-sm">
      <Switch checked={checked} onCheckedChange={onCheckedChange} aria-describedby={id}>
        {label}
      </Switch>
      <p id={id} className="text-fg-muted">
        {help}
      </p>
    </div>
  );
}
