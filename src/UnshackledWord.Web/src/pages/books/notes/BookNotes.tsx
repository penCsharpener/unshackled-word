import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  lazy,
  memo,
  type Ref,
  Suspense,
  useCallback,
  useEffect,
  useImperativeHandle,
  useRef,
  useState,
} from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { useToast } from "@/components/Toast";
import { ApiError, describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { type BookNote, bookNoteKeys, bookNotesApi, refreshBookNotes } from "@/lib/bookNotes/api";
import { noteReference } from "@/lib/bookNotes/reference";
import { formatDate } from "@/lib/format";
import type { Book } from "@/lib/library/types";
import { noteExcerpt } from "@/lib/notes/api";
import { NoteDialog } from "./NoteDialog";
import { NotesDownload } from "./NotesDownload";

const NoteView = lazy(() => import("@/components/NoteView").then((m) => ({ default: m.NoteView })));

const TARGET = "pointer-coarse:min-h-11";

export interface BookNotesHandle {
  /** Opens the dialog for a new note. */
  write: () => void;
}

/**
 * "Meine Notizen" of a book page: the list with one note open at a time, and the dialog to write. The list holds the
 * notes and the dialog holds the draft, so typing renders no row.
 */
export const BookNotes = memo(function BookNotes({
  book,
  ref,
  onWriting,
}: {
  book: Book;
  ref?: Ref<BookNotesHandle>;
  /** Told when the dialog opens and closes: until then the page must not take it away. */
  onWriting?: (writing: boolean) => void;
}) {
  const { t } = useTranslation();
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const toast = useToast();
  const list = useQuery({
    queryKey: bookNoteKeys.list(book.id, user?.userId),
    queryFn: ({ signal }) => bookNotesApi.list(book.id, signal),
    enabled: !!user,
    // may have been written on another device
    staleTime: 0,
  });
  const [openId, setOpenId] = useState<string | null>(null);
  /** The dialog: a new note (null) or the note as it was when "Bearbeiten" was pressed. */
  const [editing, setEditing] = useState<{ note: BookNote | null } | null>(null);
  const [deleting, setDeleting] = useState<BookNote | null>(null);
  const heading = useRef<HTMLHeadingElement>(null);

  const toggle = useCallback((id: string) => setOpenId((open) => (open === id ? null : id)), []);
  const edit = useCallback((note: BookNote) => setEditing({ note }), []);
  const write = useCallback(() => setEditing({ note: null }), []);
  useImperativeHandle(ref, () => ({ write }), [write]);

  const writing = editing !== null;
  useEffect(() => {
    if (!writing) return;
    onWriting?.(true);
    return () => onWriting?.(false);
  }, [writing, onWriting]);

  // the button that opened the question or the dialog may be gone
  const focusHeading = () => setTimeout(() => heading.current?.focus());
  const remove = useMutation({
    mutationFn: async ({ id }: BookNote) => {
      try {
        await bookNotesApi.remove(id);
      } catch (error) {
        // gone already, which is what was asked for
        if (!(error instanceof ApiError && error.status === 404)) throw error;
      }
    },
    onSuccess: () => {
      toast.show(t("bookNotes.deleted"));
      setDeleting(null);
      focusHeading();
      refreshBookNotes(queryClient);
    },
  });
  const closeDelete = () => {
    remove.reset();
    setDeleting(null);
  };

  const notes = list.data;
  return (
    <section
      aria-labelledby="book-notes"
      className="flex min-w-0 flex-col gap-3 rounded-lg border border-border bg-surface p-4"
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 id="book-notes" ref={heading} tabIndex={-1} className="text-lg font-semibold">
          {t("bookNotes.title")}
          {!!notes?.length && (
            <span className="text-sm font-normal text-fg-muted"> ({notes.length})</span>
          )}
        </h2>
        {!!notes?.length && (
          <Button className={TARGET} onClick={write}>
            {t("bookNotes.write")}
          </Button>
        )}
      </div>
      {!notes ? (
        list.isError ? (
          <div className="flex flex-col items-start gap-2">
            <FormError message={describeApiError(list.error, t("bookNotes.loadFailed"))} />
            <Button className={TARGET} onClick={() => void list.refetch()}>
              {t("library.retry")}
            </Button>
          </div>
        ) : (
          <p className="text-fg-muted">{t("bookNotes.loading")}</p>
        )
      ) : notes.length === 0 ? (
        <div className="flex flex-col items-start gap-3">
          <p>{t("bookNotes.empty")}</p>
          <Button variant="primary" className={TARGET} onClick={write}>
            {t("bookNotes.write")}
          </Button>
        </div>
      ) : (
        <ul className="flex flex-col divide-y divide-border">
          {notes.map((note) => (
            <NoteRow
              key={note.id}
              note={note}
              open={note.id === openId}
              onToggle={toggle}
              onEdit={edit}
              onDelete={setDeleting}
            />
          ))}
        </ul>
      )}
      {!!notes?.length && <NotesDownload bookId={book.id} />}
      {editing && (
        <NoteDialog
          book={book}
          note={editing.note}
          onClose={() => setEditing(null)}
          onSaved={(saved) => {
            setEditing(null);
            setOpenId(saved.id);
          }}
          onDeleted={() => {
            setEditing(null);
            focusHeading();
          }}
        />
      )}
      <Dialog
        touch
        open={deleting !== null}
        onClose={closeDelete}
        dismissible={!remove.isPending}
        title={t("notes.deleteTitle")}
        footer={
          <>
            <Button className={TARGET} disabled={remove.isPending} onClick={closeDelete}>
              {t("notes.cancel")}
            </Button>
            <Button
              variant="primary"
              className={TARGET}
              disabled={remove.isPending}
              onClick={() => deleting && remove.mutate(deleting)}
            >
              {t("notes.deleteConfirm")}
            </Button>
          </>
        }
      >
        {deleting && (
          <div className="flex flex-col gap-3">
            <p>{t("bookNotes.deleteText", { reference: noteReference(t, deleting) })}</p>
            <FormError
              message={remove.error ? describeApiError(remove.error, t("notes.deleteError")) : ""}
            />
          </div>
        )}
      </Dialog>
    </section>
  );
});

const NoteRow = memo(function NoteRow({
  note,
  open,
  onToggle,
  onEdit,
  onDelete,
}: {
  note: BookNote;
  open: boolean;
  onToggle: (id: string) => void;
  onEdit: (note: BookNote) => void;
  onDelete: (note: BookNote) => void;
}) {
  const { t, i18n } = useTranslation();
  return (
    <li className="flex min-w-0 flex-col gap-2 py-1">
      <Button
        variant="ghost"
        size="sm"
        className="w-full flex-col items-stretch text-start pointer-coarse:min-h-11"
        aria-expanded={open}
        onClick={() => onToggle(note.id)}
      >
        <span className="flex flex-wrap items-baseline justify-between gap-x-3">
          <span className="font-semibold">{noteReference(t, note)}</span>
          <span className="text-xs text-fg-muted">{formatDate(note.updatedAt, i18n.language)}</span>
        </span>
        {!open && (
          <span className="block min-w-0 font-normal break-words">
            {noteExcerpt(note.bodyLinked)}
          </span>
        )}
      </Button>
      {open && (
        <div className="flex min-w-0 flex-col gap-3 px-2 pb-2 break-words">
          <Suspense fallback={<p className="text-fg-muted">{t("bookNotes.loading")}</p>}>
            <NoteView markdown={note.bodyLinked} plainFallback />
          </Suspense>
          <div className="flex flex-wrap gap-2">
            <Button size="sm" className={TARGET} onClick={() => onEdit(note)}>
              {t("bookNotes.edit")}
            </Button>
            <Button size="sm" variant="ghost" className={TARGET} onClick={() => onDelete(note)}>
              {t("notes.delete")}
            </Button>
          </div>
        </div>
      )}
    </li>
  );
});
