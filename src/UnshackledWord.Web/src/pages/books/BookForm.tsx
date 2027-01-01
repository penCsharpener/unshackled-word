import { useMutation, useQueryClient } from "@tanstack/react-query";
import {
  type FormEvent,
  memo,
  type ReactElement,
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { CreatablePicker, type PickerCreate, type PickerEntry } from "@/components/CreatablePicker";
import { FormError } from "@/components/FormError";
import { IsbnFields, type IsbnRefusal } from "@/components/IsbnFields";
import { TextField, type TextFieldProps } from "@/components/TextField";
import { useToast } from "@/components/Toast";
import i18n from "@/i18n";
import { describeApiError } from "@/lib/api";
import { checkIsbn, isbnRow } from "@/lib/isbn";
import { libraryApi, libraryProblem } from "@/lib/library/api";
import {
  authorEntry,
  authorName,
  type BookDraft,
  type BookErrors,
  type BookField,
  draftFrom,
  maxYear,
  pageNumber,
  publisherEntry,
  serverErrors,
  toRequest,
  validate,
} from "@/lib/library/form";
import { type Book, LIBRARY_LIMITS, type SaveBookRequest } from "@/lib/library/types";
import { readingsApi, refreshReadings } from "@/lib/readings/api";
import { NewAuthorForm, NewPublisherForm } from "./NewEntryForms";
import { SimilarTitles } from "./SimilarTitles";
import { useKnownIsbns } from "./useKnownIsbns";

const searchAuthors = async (query: string, signal?: AbortSignal) =>
  (await libraryApi.authors(query, signal)).map((author) => ({
    ...authorEntry(author),
    trailing: i18nBooks(author.bookCount),
  }));

const searchPublishers = async (query: string, signal?: AbortSignal) =>
  (await libraryApi.publishers(query, signal)).map((publisher) => ({
    ...publisherEntry(publisher),
    trailing: i18nBooks(publisher.bookCount),
  }));

const i18nBooks = (count: number) => i18n.t("library.books", { count });

const SECTION = "flex flex-col gap-4 rounded-lg border border-border bg-surface p-4";

/** A labelled input with help and error; re-renders only with its own value. */
const Field = memo(function Field<K extends string>({
  name,
  help,
  error,
  onValue,
  ...props
}: Omit<TextFieldProps, "onChange" | "invalid"> & {
  name: K;
  help?: string;
  error: string;
  onValue: (name: K, value: string) => void;
}) {
  return (
    <div className="flex min-w-0 flex-col gap-1">
      <TextField
        required={false}
        {...props}
        invalid={!!error}
        onChange={(value) => onValue(name, value)}
      />
      {help && <p className="text-sm text-fg-muted">{help}</p>}
      <FormError message={error} />
    </div>
  );
}) as <K extends string>(
  props: Omit<TextFieldProps, "onChange" | "invalid"> & {
    name: K;
    help?: string;
    error: string;
    onValue: (name: K, value: string) => void;
  },
) => ReactElement;

type TextName =
  "title" | "subtitle" | "firstPage" | "lastPage" | "year" | "edition" | "description";

export interface BookFormProps {
  /** The book to change; absent: a new one. */
  book?: Book;
  onSaved: (book: Book) => void;
  onCancel: () => void;
}

/**
 * The form of a library book in three sections, ISBN first. Errors stand at their field until it is changed; after a
 * refused save the first of them gets the focus.
 */
export function BookForm({ book, onSaved, onCancel }: BookFormProps) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const toast = useToast();
  const form = useRef<HTMLFormElement>(null);
  const sending = useRef(false);
  /** A new book only: start reading it right away. */
  const [addToMine, setAddToMine] = useState(!book);
  const [draft, setDraft] = useState<BookDraft>(() => draftFrom(book));
  const [errors, setErrors] = useState<BookErrors>({});
  /** The ISBN the server refused, with the book that holds it. */
  const [taken, setTaken] = useState<{ key: number; id: number; title: string } | null>(null);
  /** Counts the refused saves: each one moves the focus. */
  const [refused, setRefused] = useState(0);

  const known = useKnownIsbns(draft.isbns, book?.id);

  const clear = useCallback((...fields: BookField[]) => {
    setErrors((current) => {
      if (![...fields, "form" as const].some((field) => current[field])) return current;
      const next = { ...current };
      for (const field of [...fields, "form" as const]) delete next[field];
      return next;
    });
  }, []);
  const setText = useCallback(
    (name: TextName, value: string) => {
      setDraft((current) => ({ ...current, [name]: value }));
      // the order of the pages is an error of both
      if (name === "firstPage" || name === "lastPage") clear("firstPage", "lastPage");
      else clear(name);
    },
    [clear],
  );
  const setAuthors = useCallback(
    (authors: PickerEntry[]) => {
      setDraft((current) => ({ ...current, authors }));
      clear("authors");
    },
    [clear],
  );
  const setPublisher = useCallback(
    (publisher: PickerEntry[]) => {
      setDraft((current) => ({ ...current, publisher }));
      clear("publisher");
    },
    [clear],
  );
  const changeIsbn = useCallback(
    (key: number, value: string) => {
      setDraft((current) => ({
        ...current,
        isbns: current.isbns.map((row) => (row.key === key ? { ...row, value } : row)),
      }));
      setTaken((current) => (current?.key === key ? null : current));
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
  const addIsbn = useCallback(
    () => setDraft((current) => ({ ...current, isbns: [...current.isbns, isbnRow()] })),
    [],
  );

  const refusals = useMemo(() => {
    const map = new Map<number, IsbnRefusal>();
    const add = (key: number, id: number, name: string) =>
      map.set(key, {
        message: t("library.knownIsbn", { book: name }),
        link: { to: `/books/${id}`, label: t("library.toBook") },
      });
    if (taken) add(taken.key, taken.id, taken.title);
    for (const [key, other] of known) {
      const authors = other.authors.map(authorName).join("; ");
      const pages = t("library.pages", { count: other.lastPage - other.firstPage + 1 });
      add(key, other.id, `${other.title} · ${authors} · ${pages}`);
    }
    return map;
  }, [known, taken, t]);

  const authorCreate = useMemo<PickerCreate>(
    () => ({
      label: (name) =>
        name ? t("library.author.createNamed", { name }) : t("library.author.create"),
      render: (props) => <NewAuthorForm {...props} />,
    }),
    [t],
  );
  const publisherCreate = useMemo<PickerCreate>(
    () => ({
      label: (name) =>
        name ? t("library.publisher.createNamed", { name }) : t("library.publisher.create"),
      render: (props) => <NewPublisherForm {...props} />,
    }),
    [t],
  );

  const save = useMutation({
    mutationFn: async ({ request, start }: { request: SaveBookRequest; start: boolean }) => {
      const saved = book
        ? await libraryApi.updateBook(book.id, request)
        : await libraryApi.createBook(request);
      if (!start) return { saved, failed: false };
      try {
        await readingsApi.create({ bookId: saved.id });
        return { saved, failed: false };
      } catch {
        // the book is saved; reading it can be started on its page
        return { saved, failed: true };
      }
    },
    onSuccess: ({ saved, failed }) => {
      refreshReadings(queryClient);
      if (failed)
        toast.show(t("bookReading.startAfterSaveFailed", { title: saved.title }), "error");
      else toast.show(t("library.saved", { title: saved.title }));
      onSaved(saved);
    },
    onError: (error) => {
      const problem = libraryProblem(error);
      const row =
        problem?.code === "isbnInUse"
          ? draft.isbns.find((other) => {
              const check = checkIsbn(other.value);
              return "isbn13" in check && check.isbn13 === problem.isbn;
            })
          : undefined;
      if (row && problem?.book) setTaken({ key: row.key, ...problem.book });
      else
        setErrors(
          (problem && serverErrors(problem.code)) ?? {
            form: describeApiError(error, t("library.saveFailed")),
          },
        );
      setRefused((count) => count + 1);
    },
    onSettled: () => {
      sending.current = false;
    },
  });

  useEffect(() => {
    if (refused > 0)
      form.current?.querySelector<HTMLElement>('[aria-invalid="true"], [data-invalid]')?.focus();
  }, [refused]);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (sending.current) return;
    const open = form.current?.querySelector("[data-create-open] input");
    if (open instanceof HTMLElement) {
      setErrors({ form: "finishEntry" });
      open.focus();
      return;
    }
    const found = validate(draft);
    setErrors(found);
    if (Object.keys(found).length > 0 || refusals.size > 0) {
      setRefused((count) => count + 1);
      return;
    }
    sending.current = true;
    save.mutate({ request: toRequest(draft), start: addToMine });
  };

  // keys of `library.errors`; `form` may also hold the server's own sentence
  const at = (field: BookField) =>
    errors[field] ? t(`library.errors.${errors[field]}`, { max: maxYear() }) : "";
  const summary =
    errors.form === "finishEntry"
      ? t("library.finishEntry")
      : (errors.form ??
        (Object.keys(errors).length > 0 || (refused > 0 && refusals.size > 0)
          ? t("library.checkFields")
          : ""));
  // a wrong ISBN says so at its own field; only the server's refusals need a line for all of them
  const wrongRow = draft.isbns.some((row) => row.value.trim() && "error" in checkIsbn(row.value));
  const first = pageNumber(draft.firstPage);
  const last = pageNumber(draft.lastPage);

  return (
    <form ref={form} noValidate onSubmit={submit} className="flex flex-col gap-4">
      <section className={SECTION}>
        <h2 className="text-lg font-semibold">{t("library.sections.isbn")}</h2>
        <IsbnFields
          touch
          legend={t("library.sections.isbn")}
          legendHidden
          help={t("library.isbnHelp")}
          max={LIBRARY_LIMITS.isbns}
          rows={draft.isbns}
          refusals={refusals}
          error={wrongRow ? "" : at("isbns")}
          showErrors={refused > 0}
          onChange={changeIsbn}
          onAdd={addIsbn}
          onRemove={removeIsbn}
        />
      </section>

      <section className={SECTION}>
        <h2 className="text-lg font-semibold">{t("library.sections.book")}</h2>
        <div className="flex flex-col gap-1">
          <Field
            name="title"
            label={t("library.fields.title")}
            value={draft.title}
            maxLength={LIBRARY_LIMITS.titleLength}
            error={at("title")}
            onValue={setText}
          />
          <SimilarTitles title={draft.title} ownId={book?.id} />
        </div>
        <Field
          name="subtitle"
          label={t("library.fields.subtitle")}
          value={draft.subtitle}
          maxLength={LIBRARY_LIMITS.titleLength}
          error={at("subtitle")}
          onValue={setText}
        />
        <CreatablePicker
          touch
          label={t("library.fields.authors")}
          picked={draft.authors}
          onChange={setAuthors}
          searchKey="authors"
          search={searchAuthors}
          multiple
          max={LIBRARY_LIMITS.authors}
          placeholder={t("library.author.search")}
          error={at("authors")}
          create={authorCreate}
        />
        <CreatablePicker
          touch
          label={t("library.fields.publisher")}
          picked={draft.publisher}
          onChange={setPublisher}
          searchKey="publishers"
          search={searchPublishers}
          placeholder={t("library.publisher.search")}
          error={at("publisher")}
          create={publisherCreate}
        />
      </section>

      <section className={SECTION}>
        <div className="flex flex-col gap-1">
          <h2 className="text-lg font-semibold">{t("library.sections.pages")}</h2>
          <p className="text-sm text-fg-muted">{t("library.pagesHelp")}</p>
        </div>
        <div className="grid grid-cols-2 items-start gap-4 sm:grid-cols-4">
          {(["firstPage", "lastPage", "year", "edition"] as const).map((name) => (
            <Field
              key={name}
              name={name}
              label={t(`library.fields.${name}`)}
              value={draft[name]}
              inputMode={name === "edition" ? undefined : "numeric"}
              maxLength={name === "edition" ? LIBRARY_LIMITS.editionLength : 5}
              placeholder={name === "edition" ? t("library.fields.editionExample") : undefined}
              className="w-full min-w-0"
              error={at(name)}
              onValue={setText}
            />
          ))}
        </div>
        {first !== null && last !== null && last >= first && (
          <p className="text-sm text-fg-muted">{t("library.pages", { count: last - first + 1 })}</p>
        )}
        <div className="flex flex-col gap-1">
          <Field
            name="description"
            multiline
            rows={4}
            label={t("library.fields.description")}
            value={draft.description}
            maxLength={LIBRARY_LIMITS.descriptionLength}
            help={t("library.fields.descriptionHelp")}
            error={at("description")}
            onValue={setText}
          />
          <p className="text-sm text-fg-muted">
            {t("library.fields.descriptionCount", {
              length: draft.description.length,
              max: LIBRARY_LIMITS.descriptionLength,
            })}
          </p>
        </div>
      </section>

      {!book && (
        <label className="flex items-center gap-2 pointer-coarse:min-h-11">
          <input
            type="checkbox"
            className="pointer-coarse:size-5"
            checked={addToMine}
            onChange={(event) => setAddToMine(event.target.checked)}
          />
          {t("bookReading.addToMine")}
        </label>
      )}

      <div className="flex flex-wrap items-center gap-2">
        <Button
          className="pointer-coarse:min-h-11"
          type="submit"
          variant="primary"
          disabled={save.isPending}
        >
          {t("library.save")}
        </Button>
        <Button className="pointer-coarse:min-h-11" variant="ghost" onClick={onCancel}>
          {t("library.cancel")}
        </Button>
        <FormError message={summary} />
      </div>
    </form>
  );
}
