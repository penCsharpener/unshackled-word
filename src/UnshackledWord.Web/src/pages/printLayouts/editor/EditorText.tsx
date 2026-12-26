import {
  Fragment,
  type KeyboardEvent,
  type MouseEvent,
  memo,
  useLayoutEffect,
  useRef,
  useState,
} from "react";
import type { BookWord } from "@/lib/bible/bookLayout";
import { EditorWord } from "./EditorWord";

export interface EditorMark {
  text: string;
  estimated: boolean;
}

export interface EditorTextProps {
  /** All loaded words; `from` to `to` (excluded) are shown. */
  words: readonly BookWord[];
  from: number;
  to: number;
  /** Word indexes of the page: its first word up to the first word of the next one. */
  pageFrom: number;
  pageTo: number;
  marks: ReadonlyMap<number, EditorMark>;
  refused?: number;
  label: string;
  chapterName: (book: number, chapter: number) => string;
  /** Stable. */
  onPick: (key: number) => void;
  /** Focus the current word once the text is there. */
  autoFocus?: boolean;
}

/** `.`, `?`, `!` or `:` at the end of a word, also before closing quotes or brackets. */
const SENTENCE_END = /[.?!:]["'“”‘’«»›‹)\]]*$/;

const keyOf = (word: BookWord) => (word.hebRefId ?? 0) * 1000 + (word.position ?? 0);

/**
 * The part of the Bible text around a printed page. One word is in the tab order; arrow keys move by word and verse,
 * Home and End to the start of this page and of the next one.
 */
export const EditorText = memo(function EditorText({
  words,
  from,
  to,
  pageFrom,
  pageTo,
  marks,
  refused,
  label,
  chapterName,
  onPick,
  autoFocus,
}: EditorTextProps) {
  const box = useRef<HTMLElement>(null);
  const [cursor, setCursor] = useState<number>();
  const fallback = words[Math.min(Math.max(pageFrom, from), to - 1)];
  const inWindow = cursor !== undefined && words.slice(from, to).some((w) => keyOf(w) === cursor);
  const current = inWindow ? cursor : fallback && keyOf(fallback);
  const element = (key: number) => box.current?.querySelector<HTMLElement>(`[data-word="${key}"]`);

  // the text opens at the start of the page
  // biome-ignore lint/correctness/useExhaustiveDependencies: once, when the page is opened
  useLayoutEffect(() => {
    const start = current === undefined ? null : element(current);
    if (!start || !box.current) return;
    box.current.scrollTop = Math.max(0, start.offsetTop - box.current.clientHeight / 5);
    if (autoFocus) start.focus({ preventScroll: true });
  }, []);

  const click = (event: MouseEvent) => {
    const word = (event.target as HTMLElement).closest<HTMLElement>("[data-word]");
    if (!word) return;
    const key = Number(word.dataset.word);
    setCursor(key);
    onPick(key);
  };

  const keyDown = (event: KeyboardEvent) => {
    const word = (event.target as HTMLElement).closest<HTMLElement>("[data-word]");
    if (!word || event.altKey || event.ctrlKey || event.metaKey) return;
    const key = Number(word.dataset.word);
    const at = words.findIndex((w) => keyOf(w) === key);
    const sameVerse = (a: number, b: number) => words[a]?.hebRefId === words[b]?.hebRefId;
    let next: number;
    if (event.key === "ArrowRight") next = at + 1;
    else if (event.key === "ArrowLeft") next = at - 1;
    else if (event.key === "ArrowDown") {
      next = at + 1;
      while (next < to && sameVerse(next, at)) next++;
    } else if (event.key === "ArrowUp") {
      next = at;
      while (next > from && sameVerse(next - 1, at)) next--;
      if (next === at) {
        next = at - 1;
        while (next > from && sameVerse(next - 1, at - 1)) next--;
      }
    } else if (event.key === "Home") next = pageFrom;
    else if (event.key === "End") next = pageTo;
    else return;
    event.preventDefault();
    const target = words[Math.min(Math.max(next, from), to - 1)];
    if (!target) return;
    setCursor(keyOf(target));
    element(keyOf(target))?.focus();
  };

  return (
    <section
      ref={box}
      aria-label={label}
      lang="de"
      onClick={click}
      onKeyDown={keyDown}
      className="relative max-h-96 overflow-y-auto rounded-md border border-border bg-surface p-3 font-scripture leading-loose"
    >
      {words.slice(from, to).map((word, offset) => {
        const index = from + offset;
        const before = words[index - 1];
        const newChapter =
          offset === 0 || before?.book !== word.book || before?.chapter !== word.chapter;
        const newVerse = newChapter || before?.verse !== word.verse;
        const newLine = newVerse || (!!before && SENTENCE_END.test(before.text));
        const key = keyOf(word);
        const mark = marks.get(key);
        return (
          <Fragment key={key}>
            {newChapter && (
              <h3 className="mt-2 font-sans text-sm font-semibold first:mt-0">
                {chapterName(word.book ?? 0, word.chapter)}
              </h3>
            )}
            {/* every verse and sentence on its own line; a chapter heading breaks already */}
            {newLine && !newChapter && <br />}
            {newVerse && <sup className="mr-0.5 font-sans text-accent">{word.verse}</sup>}
            <EditorWord
              wordKey={key}
              text={word.text}
              mark={mark?.text ?? ""}
              estimated={mark?.estimated ?? false}
              outside={index < pageFrom || index >= pageTo}
              current={key === current}
              refused={key === refused}
            />{" "}
          </Fragment>
        );
      })}
    </section>
  );
});
