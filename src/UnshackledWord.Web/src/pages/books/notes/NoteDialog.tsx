import { useMutation, useQueryClient } from "@tanstack/react-query";
import { lazy, Suspense, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useBlocker } from "react-router";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { TextField } from "@/components/TextField";
import { useToast } from "@/components/Toast";
import { ApiError, describeApiError } from "@/lib/api";
import {
  type BookNote,
  type BookNoteInput,
  bookNotesApi,
  NOTE_LIMITS,
  refreshBookNotes,
} from "@/lib/bookNotes/api";
import { libraryProblem } from "@/lib/library/api";
import type { Book } from "@/lib/library/types";

const NoteEditor = lazy(() =>
  import("@/components/NoteEditor").then((m) => ({ default: m.NoteEditor })),
);

const TARGET = "pointer-coarse:min-h-11";
const FIELDS = ["page", "toPage", "line"] as const;
type Field = (typeof FIELDS)[number];
type Reference = Record<Field, string>;
type Errors = Partial<Record<Field | "body", string>>;
/** Codes of a refused save that have a message of their own. */
const REFUSALS = ["unknownBook", "tooManyNotes", "noteChanged", "notFound"];

const text = (value: number | undefined) => (value === undefined ? "" : String(value));

/** The numbers of the reference, and the message key of every field that cannot be saved. */
function check({ page, toPage, line }: Reference) {
  const errors: Errors = {};
  const read = (value: string, max: number) => {
    const number = Number(value);
    return /^\d+$/.test(value) && number >= 1 && number <= max ? number : null;
  };
  const [from, to, at] = [page.trim(), toPage.trim(), line.trim()];
  const values: Pick<BookNoteInput, "fromPage" | "toPage" | "line"> = {};
  if (from) {
    const number = read(from, NOTE_LIMITS.page);
    if (number === null) errors.page = "page";
    else values.fromPage = number;
  } else if (to || at) errors.page = "pageMissing";
  if (to) {
    const number = read(to, NOTE_LIMITS.page);
    if (number === null) errors.toPage = "page";
    else if (values.fromPage !== undefined && number <= values.fromPage) errors.toPage = "toPage";
    else values.toPage = number;
  }
  if (at) {
    const number = read(at, NOTE_LIMITS.line);
    if (number === null) errors.line = "line";
    else values.line = number;
  }
  return { values, errors };
}

/**
 * Writes a new note or changes one. It holds the draft: nothing is dropped without a question, neither on closing nor
 * on leaving the page, and a refused save keeps the text.
 */
export function NoteDialog({
  book,
  note,
  onClose,
  onSaved,
  onDeleted,
}: {
  book: Book;
  /** null: a new note */
  note: BookNote | null;
  onClose: () => void;
  onSaved: (note: BookNote) => void;
  onDeleted: () => void;
}) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [initial] = useState<Reference>(() => ({
    page: text(note?.fromPage),
    toPage: text(note?.toPage),
    line: text(note?.line),
  }));
  const [reference, setReference] = useState(initial);
  const [body, setBody] = useState(note?.bodyMarkdown ?? "");
  const [errors, setErrors] = useState<Errors>({});
  const [asking, setAsking] = useState(false);
  const [host, setHost] = useState<HTMLDivElement | null>(null);
  const pageField = useRef<HTMLInputElement>(null);
  const fields = useRef<HTMLDivElement>(null);

  const dirty =
    body !== (note?.bodyMarkdown ?? "") || FIELDS.some((key) => reference[key] !== initial[key]);

  const save = useMutation({
    mutationFn: ({ input, asNew }: { input: BookNoteInput; asNew: boolean }) =>
      note && !asNew
        ? bookNotesApi.update(note.id, input, note.updatedAt)
        : bookNotesApi.create(book.id, input),
    onSuccess: (saved) => {
      toast.show(t("bookNotes.saved"));
      refreshBookNotes(queryClient);
      onSaved(saved);
    },
    onError: (error) => {
      const code = libraryProblem(error)?.code;
      if (code === "page" || code === "toPage" || code === "line") {
        setErrors({ [code]: code });
      } else if (code === "body") setErrors({ body: "body" });
      // the list shows what is stored now
      else if (code === "noteChanged" || code === "notFound") refreshBookNotes(queryClient);
    },
  });
  const remove = useMutation({
    mutationFn: async ({ id }: BookNote) => {
      try {
        await bookNotesApi.remove(id);
      } catch (error) {
        if (!(error instanceof ApiError && error.status === 404)) throw error;
      }
    },
    onSuccess: () => {
      toast.show(t("bookNotes.deleted"));
      refreshBookNotes(queryClient);
      onDeleted();
    },
  });

  const blocker = useBlocker(
    ({ currentLocation, nextLocation }) =>
      dirty && currentLocation.pathname !== nextLocation.pathname,
  );
  useEffect(() => {
    if (!dirty) return;
    const handler = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener("beforeunload", handler);
    return () => window.removeEventListener("beforeunload", handler);
  }, [dirty]);

  // the field is marked only after the render
  useEffect(() => {
    if (FIELDS.some((key) => errors[key])) {
      fields.current?.querySelector<HTMLInputElement>('[aria-invalid="true"]')?.focus();
    }
  }, [errors]);

  const submit = (markdown: string, asNew = false) => {
    const checked = check(reference);
    const found: Errors = checked.errors;
    if (!markdown.trim()) found.body = "body";
    setErrors(found);
    save.reset();
    if (Object.keys(found).length > 0) return;
    save.mutate({ input: { ...checked.values, bodyMarkdown: markdown }, asNew });
  };

  const requestClose = () => {
    if (save.isPending || remove.isPending) return;
    if (dirty) setAsking(true);
    else onClose();
  };
  const keep = () => {
    setAsking(false);
    if (blocker.state === "blocked") blocker.reset();
  };
  const discard = () => {
    if (blocker.state === "blocked") blocker.proceed();
    onClose();
  };

  const code = libraryProblem(save.error)?.code ?? "";
  const failure = save.error ?? remove.error;
  const message = errors.body
    ? t("bookNotes.error.body")
    : !failure || FIELDS.some((key) => errors[key])
      ? null
      : REFUSALS.includes(code)
        ? t(`bookNotes.error.${code}`)
        : describeApiError(failure, t(save.error ? "bookNotes.saveFailed" : "notes.deleteError"));

  const page = Number(reference.page);
  const last = Number(reference.toPage);
  const outside = (value: number) => value > 0 && (value < book.firstPage || value > book.lastPage);
  const hint = outside(page) || outside(last) ? "outside" : page > 0 ? "optional" : "wholeBook";

  return (
    <Dialog
      touch
      open
      onClose={requestClose}
      title={t(note ? "bookNotes.editTitle" : "bookNotes.newTitle")}
      description={book.title}
      initialFocusRef={note ? undefined : pageField}
    >
      <div className="flex flex-col gap-3">
        <div ref={fields} className="flex flex-col gap-1">
          <div className="grid grid-cols-3 items-start gap-2">
            {FIELDS.map((key) => (
              <div key={key} className="flex min-w-0 flex-col gap-1">
                <TextField
                  touch
                  required={false}
                  className="w-full min-w-0"
                  inputRef={key === "page" ? pageField : undefined}
                  label={t(`bookNotes.field.${key}`)}
                  value={reference[key]}
                  inputMode="numeric"
                  autoComplete="off"
                  maxLength={5}
                  invalid={!!errors[key]}
                  onChange={(value) => {
                    setReference((current) => ({ ...current, [key]: value }));
                    setErrors({});
                  }}
                />
                {errors[key] && (
                  <p role="alert" className="text-sm text-sev-error">
                    {t(`bookNotes.error.${errors[key]}`)}
                  </p>
                )}
              </div>
            ))}
          </div>
          <p className="text-sm text-fg-muted">
            {t(`bookNotes.hint.${hint}`, { first: book.firstPage, last: book.lastPage })}
          </p>
        </div>
        {/* menus of the editor; above its toolbar, which has a z-index of its own */}
        <div ref={setHost} className="relative z-10" />
        <Suspense fallback={<p className="text-fg-muted">{t("bookNotes.loading")}</p>}>
          <NoteEditor
            touch
            label={t("bookNotes.field.body")}
            initialMarkdown={note?.bodyMarkdown}
            showVisibility={false}
            autoFocus={note !== null}
            sourceFallback
            saving={save.isPending}
            deleting={remove.isPending}
            error={message}
            errorAction={
              (code === "noteChanged" || code === "notFound") && (
                <Button
                  className={`self-start ${TARGET}`}
                  disabled={save.isPending}
                  onClick={() => submit(body, true)}
                >
                  {t("bookNotes.saveAsNew")}
                </Button>
              )
            }
            onChange={(markdown) => {
              setBody(markdown);
              setErrors((current) => (current.body ? {} : current));
            }}
            onSave={(markdown) => submit(markdown)}
            onCancel={requestClose}
            onDelete={note ? () => remove.mutate(note) : undefined}
            overlayContainer={host}
          />
        </Suspense>
      </div>
      <Dialog
        touch
        open={asking || blocker.state === "blocked"}
        onClose={keep}
        title={t("bookNotes.discardTitle")}
        footer={
          <>
            <Button className={TARGET} onClick={keep}>
              {t("bookNotes.keepWriting")}
            </Button>
            <Button variant="primary" className={TARGET} onClick={discard}>
              {t("bookNotes.discard")}
            </Button>
          </>
        }
      >
        <p>{t("bookNotes.discardText")}</p>
      </Dialog>
    </Dialog>
  );
}
