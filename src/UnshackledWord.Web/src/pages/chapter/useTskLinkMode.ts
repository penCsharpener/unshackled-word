import {
  type DragEvent as ReactDragEvent,
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from "react";
import { crossReferenceKey } from "@/components/CrossReferenceList";
import { isProposal, useLinkTskWord, wordLinkRequest } from "@/lib/bible/tskCuration";
import type { ChapterRef, CrossReference, WordToken } from "@/lib/bible/types";
import type { WordPoint } from "@/lib/notes/selection";
import type { VerseLinkMode } from "./VerseReferences";

const samePoint = (a: WordPoint | undefined, b: WordPoint) =>
  a?.verse === b.verse && a.index === b.index;

/**
 * Link mode (roadmap 0024.5f, every logged-in user since 0024.6f): references of one verse are selected in the side panel
 * and dropped (drag) or placed (tap / Enter) on a word of that verse. `available`: logged in and the TSK is shown.
 */
export function useTskLinkMode(
  available: boolean,
  chapter: ChapterRef | null,
  referencesByVerse: ReadonlyMap<number, CrossReference[]>,
) {
  const [switchedOn, setSwitchedOn] = useState(false);
  /** Ctrl held (desktop): link mode meanwhile, so Ctrl-clicking pills selects several without the switch. */
  const [ctrlHeld, setCtrlHeld] = useState(false);
  const [selection, setSelection] = useState<{ verse: number; keys: string[] }>();
  /** The last placement was sent as a suggestion (202, non-maintainers): the hint bar confirms it. */
  const [proposed, setProposed] = useState(false);
  // A selection (or the confirmation) keeps link mode on after Ctrl is released, until it is placed or cancelled.
  const on = available && (switchedOn || ctrlHeld || selection !== undefined || proposed);
  useEffect(() => {
    if (!available) {
      setCtrlHeld(false);
      return;
    }
    const down = (event: KeyboardEvent) => event.key === "Control" && setCtrlHeld(true);
    const up = (event: KeyboardEvent) => event.key === "Control" && setCtrlHeld(false);
    const release = () => setCtrlHeld(false);
    window.addEventListener("keydown", down);
    window.addEventListener("keyup", up);
    window.addEventListener("blur", release);
    return () => {
      window.removeEventListener("keydown", down);
      window.removeEventListener("keyup", up);
      window.removeEventListener("blur", release);
    };
  }, [available]);
  const [drag, setDrag] = useState<{ verse: number; references: CrossReference[] }>();
  const [dropHover, setDropHover] = useState<WordPoint>();
  /** Last word a link was placed on: Shift on the next drop extends to a range from it. */
  const lastDrop = useRef<{ verse: number; position: number }>(undefined);
  const save = useLinkTskWord();
  const clear = useCallback(() => {
    setSelection(undefined);
    setProposed(false);
  }, []);
  useEffect(() => {
    if (on) return;
    clear();
    setDrag(undefined);
    setDropHover(undefined);
  }, [on, clear]);

  const onSelectedChange = useCallback((verse: number, keys: string[]) => {
    setSelection(keys.length > 0 ? { verse, keys } : undefined);
    setProposed(false);
  }, []);
  const onDragStart = useCallback((verse: number, references: CrossReference[]) => {
    setDrag({ verse, references });
  }, []);
  const onDragEnd = useCallback(() => {
    setDrag(undefined);
    setDropHover(undefined);
  }, []);
  const verseLink = useMemo<VerseLinkMode>(
    () => ({ dragging: drag !== undefined, onSelectedChange, onDragStart, onDragEnd }),
    [drag, onSelectedChange, onDragStart, onDragEnd],
  );

  function linkTo(verse: number, references: CrossReference[], word: WordToken, extend: boolean) {
    const position = word.basePosition;
    if (!chapter || references.length === 0 || position === undefined) return;
    const last = lastDrop.current;
    const from = extend && last?.verse === verse ? last.position : position;
    if (!extend || last?.verse !== verse) lastDrop.current = { verse, position };
    save.mutate(
      wordLinkRequest(
        { bookId: chapter.bookId, chapter: chapter.chapter, verse },
        references,
        from,
        position,
      ),
      {
        onSuccess: (result) => {
          setSelection(undefined);
          setProposed(isProposal(result));
        },
      },
    );
  }

  return {
    on,
    /** The switch: off also drops what is selected. */
    setOn: (value: boolean) => {
      setSwitchedOn(value);
      if (!value) clear();
    },
    selection,
    proposed,
    pending: save.isPending,
    error: save.isError ? save.error : null,
    clearSelection: () => setSelection(undefined),
    cancel: () => {
      clear();
      save.reset();
    },
    /** Another chapter: nothing selected, no range to extend. */
    reset: useCallback(() => {
      setSelection(undefined);
      lastDrop.current = undefined;
    }, []),
    verseLink: on ? verseLink : undefined,
    /** The verse whose words take the dragged or selected references; words of other verses are no targets. */
    targetVerse: on ? (drag?.verse ?? selection?.verse) : undefined,
    isDropHover: (point: WordPoint) => samePoint(dropHover, point),
    /** Tap or Enter on a word: places the selection, in list order, if the word is in its verse. */
    place: (point: WordPoint, word: WordToken, extend: boolean) => {
      if (!selection || point.verse !== selection.verse) return;
      const keys = new Set(selection.keys);
      const references = (referencesByVerse.get(selection.verse) ?? []).filter((r) =>
        keys.has(crossReferenceKey(r)),
      );
      linkTo(point.verse, references, word, extend);
    },
    dragOver: (event: ReactDragEvent, point: WordPoint) => {
      if (!drag) return;
      event.preventDefault();
      try {
        event.dataTransfer.dropEffect = "link";
      } catch {
        // no data transfer (tests)
      }
      if (!samePoint(dropHover, point)) setDropHover(point);
    },
    dragLeave: (point: WordPoint) =>
      setDropHover((current) => (samePoint(current, point) ? undefined : current)),
    drop: (event: ReactDragEvent, point: WordPoint, word: WordToken) => {
      event.preventDefault();
      const references = drag?.references ?? [];
      onDragEnd();
      linkTo(point.verse, references, word, event.shiftKey);
    },
  };
}
