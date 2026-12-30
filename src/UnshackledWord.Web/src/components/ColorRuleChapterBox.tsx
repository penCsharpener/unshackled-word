import { useQuery } from "@tanstack/react-query";
import { memo, useId, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { describeApiError } from "@/lib/api";
import { ELB1871_ONLY_LEVEL } from "@/lib/bible/api";
import { bookName } from "@/lib/bible/books";
import { useLxxForm } from "@/lib/bible/lxx";
import { chapterWordsQuery, useBibleStructure } from "@/lib/bible/queries";
import { useChapterOriginals, useLxxChapter } from "@/lib/bible/sidePanel";
import type { ChapterRef, GetWordsOfChapterResponse } from "@/lib/bible/types";
import { separatorAfter } from "@/lib/bible/words";
import {
  type ChapterText,
  chapterTexts,
  germanKeyVerses,
  isInRule,
  type KeyVerse,
  type KeyWord,
  lxxKeyVerses,
  originalKeyVerses,
} from "@/lib/colorLayers/chapterKeys";
import { BookChapterPicker } from "./BookChapterPicker";
import { Button } from "./Button";
import { FormError } from "./FormError";

export interface ColorRuleChapterBoxProps {
  /** Strong's numbers of the rule; their words are marked. */
  keys: readonly string[];
  /** A click on a word, with its Strong's numbers (`toggleKeys`). Keep stable. */
  onToggle: (keys: readonly string[]) => void;
}

const germanVerses = (response: GetWordsOfChapterResponse) => germanKeyVerses(response.words);

/**
 * A Bible chapter in the rule editor: a click on a word puts its Strong's number into the rule, a second click takes it
 * out. Closed until it is wanted; the chapter and the text stay in here.
 */
export const ColorRuleChapterBox = memo(function ColorRuleChapterBox({
  keys,
  onToggle,
}: ColorRuleChapterBoxProps) {
  const { t, i18n } = useTranslation();
  const boxId = useId();
  const books = useBibleStructure().data;
  const [open, setOpen] = useState(false);
  const [chapter, setChapter] = useState<ChapterRef>();
  const [chosenText, setText] = useState<ChapterText>("german");
  const texts = chapter ? chapterTexts(chapter.bookId) : [];
  // the Septuagint stays chosen while a book of the New Testament shows its Greek text
  const text = texts.includes(chosenText) ? chosenText : "original";
  const book = books?.find((other) => other.id === chapter?.bookId);

  return (
    <div className="flex flex-col gap-2">
      <Button
        size="sm"
        className="self-start"
        aria-expanded={open}
        aria-controls={open ? boxId : undefined}
        onClick={() => setOpen(!open)}
      >
        {t(open ? "colorLayers.rule.chapter.close" : "colorLayers.rule.chapter.open")}
      </Button>
      {open && (
        <div
          id={boxId}
          className="flex min-w-0 flex-col gap-2 rounded-md border border-border bg-bg p-3"
        >
          <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
            <BookChapterPicker
              books={books}
              currentBookId={chapter?.bookId}
              currentChapter={chapter?.chapter}
              onChoose={setChapter}
            />
            {chapter && (
              <fieldset className="m-0 flex flex-wrap gap-1 border-0 p-0">
                <legend className="sr-only">{t("colorLayers.rule.chapter.text")}</legend>
                {texts.map((other) => (
                  <Button
                    key={other}
                    size="sm"
                    aria-pressed={other === text}
                    onClick={() => setText(other)}
                  >
                    {t(`colorLayers.rule.chapter.texts.${other}`)}
                  </Button>
                ))}
              </fieldset>
            )}
          </div>
          <p className="text-sm text-fg-muted">
            {t(chapter ? "colorLayers.rule.chapter.hint" : "colorLayers.rule.chapter.choose")}
          </p>
          {chapter && (
            <ChapterWords
              // a new text starts at its top
              key={`${chapter.bookId}:${chapter.chapter}:${text}`}
              label={book ? `${bookName(book, i18n.language)} ${chapter.chapter}` : ""}
              chapter={chapter}
              text={text}
              keys={keys}
              onToggle={onToggle}
            />
          )}
        </div>
      )}
    </div>
  );
});

interface ChapterWordsProps extends ColorRuleChapterBoxProps {
  label: string;
  chapter: ChapterRef;
  text: ChapterText;
}

function ChapterWords({ label, chapter, text, keys, onToggle }: ChapterWordsProps) {
  const { t } = useTranslation();
  const [lxxForm] = useLxxForm();
  const german = useQuery({
    ...chapterWordsQuery(chapter.bookId, chapter.chapter, ELB1871_ONLY_LEVEL),
    enabled: text === "german",
    select: germanVerses,
  });
  const original = useChapterOriginals(chapter, text === "original");
  const lxx = useLxxChapter(chapter, text === "lxx");
  const query = text === "german" ? german : text === "original" ? original : lxx;
  const verses = useMemo<KeyVerse[] | undefined>(() => {
    if (text === "german") return german.data;
    if (text === "original") return original.data && originalKeyVerses(original.data);
    return lxx.data && lxxKeyVerses(lxx.data, lxxForm);
  }, [text, german.data, original.data, lxx.data, lxxForm]);

  if (query.isError) {
    return (
      <FormError
        message={describeApiError(query.error, t("colorLayers.rule.chapter.loadFailed"))}
      />
    );
  }
  if (!verses) return <p role="status">{t("colorLayers.rule.chapter.loading")}</p>;
  if (verses.length === 0) return <p>{t("colorLayers.rule.chapter.empty")}</p>;
  const hebrew = text === "original" && original.data?.language === "hebrew";
  const font =
    text === "german"
      ? "font-scripture text-lg"
      : `font-original ${hebrew ? "text-2xl" : "text-xl"}`;
  return (
    <section
      aria-label={label}
      lang={text === "german" ? "de" : hebrew ? "he" : "grc"}
      dir={hebrew ? "rtl" : "ltr"}
      className={`flex max-h-80 flex-col gap-1 overflow-y-auto overscroll-contain leading-relaxed ${font}`}
    >
      {verses.map(({ verse, words }) => (
        <p key={verse}>
          <span className="pe-1 font-sans text-xs text-fg-muted">{verse}</span>
          {words.map((word) => (
            <ChapterWord
              key={word.id}
              word={word}
              pressed={isInRule(keys, word.keys)}
              onToggle={onToggle}
            />
          ))}
        </p>
      ))}
    </section>
  );
}

/** One word; a change of the rule re-renders only the words it marks or unmarks. */
const ChapterWord = memo(function ChapterWord({
  word,
  pressed,
  onToggle,
}: {
  word: KeyWord;
  pressed: boolean;
  onToggle: (keys: readonly string[]) => void;
}) {
  return (
    <>
      {word.keys.length > 0 ? (
        <Button
          variant="inline"
          aria-pressed={pressed}
          title={word.keys.join(", ")}
          className="hover:bg-surface-muted aria-pressed:bg-mark-same aria-pressed:underline"
          onClick={() => onToggle(word.keys)}
        >
          {word.text}
        </Button>
      ) : (
        <span className="px-0.5 text-fg-muted">{word.text}</span>
      )}
      {separatorAfter(word.text)}
    </>
  );
});
