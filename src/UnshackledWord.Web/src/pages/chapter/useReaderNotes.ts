import { useEffect, useRef, useState } from "react";
import { useLocation } from "react-router";
import { type NotesOverlayRequest, noteTarget } from "@/components/NotesOverlay";
import type { ChapterRef } from "@/lib/bible/types";
import { anchorFor, type Note, type NoteTarget } from "@/lib/notes/api";
import { useUpdateNote } from "@/lib/notes/queries";

export interface ReaderNotesOptions {
  /** the chapter the overlay and new notes belong to */
  chapter: ChapterRef | null;
  notes: readonly Note[] | undefined;
  /** Drops the words marked for a note. */
  clearSelection: () => void;
}

/** The notes overlay of the reader and what opens it, the same in both views. */
export function useReaderNotes({ chapter, notes, clearSelection }: ReaderNotesOptions) {
  const [request, setRequest] = useState<NotesOverlayRequest>();
  /** Own drifted note being re-anchored: the next selection's action moves it there. */
  const [reanchor, setReanchor] = useState<Note>();
  const updateNote = useUpdateNote();
  /** last verse note action, so a shift-click on a second verse's action makes it a range */
  const lastVerseDraft = useRef<number>(undefined);
  /** The overlay at a note: its passage is the marker's anchor (verse markers: the verse). */
  function openNote(id: string, passage?: NoteTarget) {
    const note = notes?.find((n) => n.id === id);
    setRequest({
      passage: passage ?? (note ? noteTarget(note) : { kind: "chapter" }),
      noteId: id,
    });
  }
  /** The overlay in write mode for a new note at `target`. */
  function startNote(target: NoteTarget) {
    setRequest({
      passage: target,
      write: true,
      filter: target.kind === "chapter" ? "chapter" : "passage",
    });
  }
  function startVerseNote(verse: number, extend: boolean) {
    // shift-click on a second verse's note action turns the last verse note action into a range
    const from = lastVerseDraft.current;
    lastVerseDraft.current = verse;
    if (extend && from !== undefined && from !== verse) {
      startNote({ kind: "verses", verse: Math.min(from, verse), endVerse: Math.max(from, verse) });
      return;
    }
    startNote({ kind: "verse", verse });
  }
  function actOnSelection(target: NoteTarget) {
    if (!chapter) return;
    const note = reanchor;
    if (note) {
      updateNote.mutate(
        {
          id: note.id,
          bodyMarkdown: note.bodyMarkdown,
          anchor: anchorFor(chapter.bookId, chapter.chapter, target),
        },
        {
          onSuccess: () => {
            setReanchor(undefined);
            clearSelection();
            openNote(note.id);
          },
        },
      );
      return;
    }
    clearSelection();
    startNote(target);
  }
  function startReanchor(note: Note) {
    updateNote.reset();
    clearSelection();
    setReanchor(note);
    setRequest(undefined);
  }
  return {
    request,
    setRequest,
    reanchor,
    setReanchor,
    updateNote,
    openNote,
    startNote,
    startVerseNote,
    actOnSelection,
    startReanchor,
    /** Another chapter: nothing open, nothing to re-anchor. */
    reset: () => {
      setRequest(undefined);
      setReanchor(undefined);
      lastVerseDraft.current = undefined;
    },
  };
}

/** `?note=<id>` (link from "Meine Notizen") opens the notes overlay at that note once per chapter visit. */
export function useNoteLink(
  chapter: ChapterRef | null,
  notes: readonly Note[] | undefined,
  openNote: (id: string) => void,
) {
  const param = new URLSearchParams(useLocation().search).get("note");
  const opened = useRef<string | undefined>(undefined);
  const known = param !== null && (notes ?? []).some((n) => n.id === param);
  const bookId = chapter?.bookId;
  const chapterNumber = chapter?.chapter;
  // biome-ignore lint/correctness/useExhaustiveDependencies: openNote only sets local state
  useEffect(() => {
    if (!param || !known) return;
    const key = `${bookId}:${chapterNumber}:${param}`;
    if (opened.current === key) return;
    opened.current = key;
    openNote(param);
  }, [param, known, bookId, chapterNumber]);
}
