import { memo, useSyncExternalStore } from "react";
import { NoteMarker } from "@/components/NoteMarker";
import type { NoteTarget } from "@/lib/notes/api";
import type { NoteSelectionActionProps } from "./NoteSelectionAction";
import type { PageMark } from "./ReaderWord";

/** A note marker in the margin of the line holding the word `index` of the laid out book. */
export interface BookNoteEntry {
  index: number;
  chapter: number;
  noteId: string;
  /** what the overlay opens at */
  passage: NoteTarget;
  label: string;
  count: number;
  own: boolean;
}

export interface BookMarkState {
  /** by word index */
  page: ReadonlyMap<number, PageMark>;
  /** words of the passage of a link (`?v=`) */
  passage: ReadonlySet<number>;
  /** words with TSK word links */
  links: ReadonlySet<number>;
  notes: ReadonlyMap<number, readonly BookNoteEntry[]>;
  /** the action below the last word of a selection */
  action?: { index: number; props: NoteSelectionActionProps };
}

const NONE: ReadonlySet<number> = new Set();

const EMPTY: BookMarkState = {
  page: new Map(),
  passage: new Set(),
  links: new Set(),
  notes: new Map(),
};

/**
 * What the page decides about its words in the book view (search, passage, note selection, note markers). Outside React:
 * every word and margin subscribes to its own part, so the pages never render anew.
 */
export class BookMarkStore {
  private state = EMPTY;
  private hovered: ReadonlySet<number> = NONE;
  private listeners = new Set<() => void>();

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  set(state: BookMarkState): void {
    this.state = state;
    this.emit();
  }

  /** The words of the reference or similar verse that is hovered in a panel: only they re-render. */
  hover(words: ReadonlySet<number> = NONE): void {
    if (words.size === 0 && this.hovered.size === 0) return;
    this.hovered = words;
    this.emit();
  }

  private emit(): void {
    for (const listener of this.listeners) listener();
  }

  page = (index: number): PageMark | undefined => {
    const mark = this.state.page.get(index);
    return mark !== "note" && this.hovered.has(index) ? "linked" : mark;
  };
  inPassage = (index: number) => this.state.passage.has(index);
  carriesLink = (index: number) => this.state.links.has(index);
  action = (index: number) =>
    this.state.action?.index === index ? this.state.action.props : undefined;

  notesIn(from: number, to: number): BookNoteEntry[] {
    const entries: BookNoteEntry[] = [];
    for (let i = from; i <= to; i++) entries.push(...(this.state.notes.get(i) ?? []));
    return entries;
  }
}

export interface BookNoteMarkersProps {
  marks: BookMarkStore;
  from: number;
  to: number;
  /** stable */
  onOpen: (entry: BookNoteEntry) => void;
}

/** The note markers of one line, in the outer margin: they take no room in the text. */
export const BookNoteMarkers = memo(function BookNoteMarkers({
  marks,
  from,
  to,
  onOpen,
}: BookNoteMarkersProps) {
  useSyncExternalStore(marks.subscribe, () =>
    marks
      .notesIn(from, to)
      .map((e) => `${e.index}:${e.noteId}:${e.count}:${e.own}:${e.label}`)
      .join("|"),
  );
  const entries = marks.notesIn(from, to);
  if (entries.length === 0) return null;
  return (
    <span className="book-notes">
      {entries.map((entry) => (
        <NoteMarker
          key={`${entry.index}:${entry.noteId}`}
          label={entry.label}
          count={entry.count}
          own={entry.own}
          onClick={() => onOpen(entry)}
        />
      ))}
    </span>
  );
});
