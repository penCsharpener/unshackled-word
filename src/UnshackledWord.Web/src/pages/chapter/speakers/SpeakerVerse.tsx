import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import type { EditorWord } from "@/lib/bible/speakerDraft";

export interface SpeakerVerseProps {
  verse: number;
  words: readonly EditorWord[];
  german: readonly string[];
  /** Speaker colour of every original word, comma separated; empty entry = none. */
  originalColors: string;
  /** Speaker colour of every German word, in the same form. */
  germanColors: string;
  /** Selected words of this verse (indices, both included); -1 = none. */
  from: number;
  to: number;
  /** Index of the first and the last word of the whole selection if it is in this verse, else -1. */
  start: number;
  end: number;
  /** A speaker is chosen: the selected words show their new colour. */
  preview: boolean;
  /** Hebrew: right to left. */
  hebrew: boolean;
  /** stable */
  onWord: (verse: number, index: number) => void;
}

/**
 * One verse of the speaker editor (roadmap 0041.6f): the original words as buttons, the German text in the speaker colours.
 * Gets only its own part of the selection, as primitive props, so a click renders only the verses it changes.
 */
export const SpeakerVerse = memo(function SpeakerVerse({
  verse,
  words,
  german,
  originalColors,
  germanColors,
  from,
  to,
  start,
  end,
  preview,
  hebrew,
  onWord,
}: SpeakerVerseProps) {
  const { t } = useTranslation();
  const colors = originalColors.split(",");
  const textColors = germanColors.split(",");
  return (
    // biome-ignore lint/a11y/useSemanticElements: a fieldset cannot be a grid container in every browser
    <div
      role="group"
      aria-label={t("bible.speakers.edit.verse", { verse })}
      data-speakers="all"
      data-editor-verse={verse}
      className="speaker-verse"
    >
      <span aria-hidden="true" className="pt-1 text-sm font-medium text-accent">
        {verse}
      </span>
      <div dir={hebrew ? "rtl" : "ltr"} className="flex min-w-0 flex-wrap items-stretch gap-1">
        {words.map((word, index) => {
          const selected = from <= index && index <= to;
          const isEnd = index === start || index === end;
          return (
            <Button
              key={word.id}
              variant="inline"
              data-editor-word={word.id}
              aria-pressed={selected}
              className={`flex min-h-10 min-w-10 flex-col items-center justify-start gap-0.5 border-2 px-1 py-0.5 ${isEnd ? "border-accent" : "border-transparent"} ${selected ? "bg-mark-same text-fg" : "hover:bg-surface-muted"}`}
              onClick={() => onWord(verse, index)}
            >
              <span
                lang={hebrew ? "he" : "grc"}
                data-speaker={colors[index] || undefined}
                className={`rounded-sm px-1 font-original leading-snug ${hebrew ? "text-2xl" : "text-xl"} ${selected && preview ? "bg-surface" : ""}`}
              >
                {word.original}
              </span>
              <span lang="de" dir="ltr" className="text-xs">
                {word.gloss || "–"}
              </span>
            </Button>
          );
        })}
      </div>
      <p lang="de" className="speaker-verse-text font-scripture text-lg leading-relaxed">
        {german.map((text, index) => (
          // biome-ignore lint/suspicious/noArrayIndexKey: the words of a verse never move
          <span key={index}>
            <span data-speaker={textColors[index] || undefined}>{text}</span>{" "}
          </span>
        ))}
      </p>
    </div>
  );
});
