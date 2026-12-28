import { type ReactNode, useLayoutEffect } from "react";
import { useTranslation } from "react-i18next";
import { noteTarget } from "@/components/NotesOverlay";
import type { VerseWords } from "@/lib/bible/types";
import type { Note, NoteTarget } from "@/lib/notes/api";
import {
  isWordSelected,
  selectionRange,
  selectionTarget,
  type WordSelection,
} from "@/lib/notes/selection";
import type { BookTokenStore } from "./BookWordButton";
import type { BookMarkStore, BookNoteEntry } from "./bookMarks";
import { bookVerseKey } from "./bookReading";
import { groupNotes } from "./noteMarkers";
import { hasPosition, isSearchHit, type SearchMarks } from "./pageMarks";
import type { PageMark } from "./ReaderWord";

/** What a selection of the book anchors (`verse` of its points is a `bookVerseKey`), and its last word. */
export function selectedTarget(selection: WordSelection, verses: readonly VerseWords[]) {
  const { anchor, focus } = selection;
  const target = selectionTarget(
    {
      anchor: { verse: anchor.verse % 1000, index: anchor.index },
      focus: { verse: focus.verse % 1000, index: focus.index },
    },
    verses,
  );
  return target && { target, end: selectionRange(selection).end };
}

export interface BookMarksOptions {
  marks: BookMarkStore;
  /** Index of the first word of every verse, by `chapter:verse`. */
  starts: ReadonlyMap<string, number>;
  tokens: BookTokenStore;
  versesOf: ReadonlyMap<number, VerseWords[]>;
  /** Chapter of the address: the passage of the link and the study data belong to it. */
  chapter: number;
  passageVerses: ReadonlySet<number>;
  searchMarks: ReadonlyMap<number, SearchMarks>;
  /** Words of the hovered reference or similar verse. */
  pillWords: (Parameters<typeof hasPosition>[0] & { verse: number }) | undefined;
  /** Words with TSK word links, by `bookVerseKey`. */
  linkedWords: ReadonlyMap<number, NonNullable<Parameters<typeof hasPosition>[0]>>;
  noteChapters: readonly number[];
  /** The notes of `noteChapters`, in that order. */
  notes: readonly (Note[] | undefined)[];
  /** e.g. "Philipper 4" */
  chapterName: (chapter: number) => string;
  selection: WordSelection | undefined;
  reanchoring: boolean;
  /** What stands beside "Notiz" under a selection of `chapter` ("Farbe"); stable. */
  actionExtra?: (selection: WordSelection, chapter: number) => ReactNode;
  /** stable */
  onAct: (target: NoteTarget) => void;
  /** stable */
  onCancel: () => void;
}

/** Writes what the page knows about its words into the mark store of the book view. */
export function useBookMarks(options: BookMarksOptions) {
  const { t } = useTranslation();
  const {
    marks,
    starts,
    tokens,
    versesOf,
    chapter,
    passageVerses,
    searchMarks,
    pillWords,
    linkedWords,
    noteChapters,
    notes,
    selection,
    reanchoring,
    actionExtra,
    onAct,
    onCancel,
  } = options;
  useLayoutEffect(() => {
    const page = new Map<number, PageMark>();
    const passage = new Set<number>();
    const links = new Set<number>();
    const noteEntries = new Map<number, BookNoteEntry[]>();
    const selected =
      selection &&
      selectedTarget(selection, versesOf.get(Math.floor(selection.anchor.verse / 1000)) ?? []);
    let action: Parameters<BookMarkStore["set"]>[0]["action"];
    for (const [number, verses] of versesOf) {
      const search = searchMarks.get(number);
      for (const verse of verses) {
        const start = starts.get(`${number}:${verse.verse}`);
        if (start === undefined) continue;
        verse.words.forEach((word, offset) => {
          const index = start + offset;
          const point = { verse: bookVerseKey(number, verse.verse), index: offset };
          const here = number === chapter;
          if (isWordSelected(selection, point)) page.set(index, "note");
          else if (here && pillWords?.verse === verse.verse && hasPosition(pillWords, word)) {
            page.set(index, "linked");
          } else if (search && isSearchHit(search, verse.verse, word)) page.set(index, "search");
          if (here && passageVerses.has(verse.verse)) passage.add(index);
          if (hasPosition(linkedWords.get(point.verse), word)) links.add(index);
          if (selected?.end.verse === point.verse && selected.end.index === offset) {
            action = {
              index,
              props: {
                target: selected.target,
                reanchoring,
                pending: selection?.pending === true,
                onAct,
                onCancel,
                extra: reanchoring ? undefined : selection && actionExtra?.(selection, number),
              },
            };
          }
        });
      }
    }

    noteChapters.forEach((number, at) => {
      const list = notes[at];
      const verses = versesOf.get(number);
      if (!list || !verses) return;
      const grouped = groupNotes(list, verses);
      const put = (
        index: number | undefined,
        of: Note[],
        passage: NoteTarget,
        label: (count: number, first: Note) => string,
      ) => {
        const first = of[0];
        if (index === undefined || !first) return;
        noteEntries.set(index, [
          ...(noteEntries.get(index) ?? []),
          {
            index,
            chapter: number,
            noteId: first.id,
            passage,
            label: label(of.length, first),
            count: of.length,
            own: of.some((n) => n.isOwn),
          },
        ]);
      };
      // the chapter first: it stands before the notes of verse 1
      const chapterNotes = grouped.byVerse.get("chapter");
      if (chapterNotes) {
        const reference = options.chapterName(number);
        put(
          starts.get(`${number}:${verses[0]?.verse}`),
          chapterNotes,
          { kind: "chapter" },
          (count) => t("notes.markerChapter", { count, reference }),
        );
      }
      for (const [verse, of] of grouped.byVerse) {
        if (verse === "chapter") continue;
        put(starts.get(`${number}:${verse}`), of, { kind: "verse", verse }, (count) =>
          t("notes.markerVerse", { count, verse }),
        );
      }
      for (const [key, of] of grouped.byWord) {
        const index = tokens.indexOf(key);
        const first = of[0];
        if (index === undefined || !first) continue;
        put(index, of, noteTarget(first), (count) =>
          t("notes.markerWords", {
            count,
            quote: first.anchor.quotedText ?? tokens.get(index)?.text ?? "",
          }),
        );
      }
    });
    marks.set({ page, passage, links, notes: noteEntries, action });
  });
}
