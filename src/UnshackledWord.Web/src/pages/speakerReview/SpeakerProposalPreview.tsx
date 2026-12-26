import { useQuery } from "@tanstack/react-query";
import { Fragment, useMemo } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { useChapterWords } from "@/lib/bible/queries";
import { useChapterOriginals } from "@/lib/bible/sidePanel";
import { assignSpeakerColors, type SpeakerColor } from "@/lib/bible/speakerColors";
import { editorVerses } from "@/lib/bible/speakerDraft";
import { originalSpeakerIds, speakingIds } from "@/lib/bible/speakers";
import type {
  GetSpeakerChapterResponse,
  Speaker,
  SpeakerProposalPreview as SpeakerPreviewData,
  SpeakerProposalWord,
} from "@/lib/bible/types";
import { speakerName } from "./shared";

interface Token {
  key: string | number;
  text: string;
  speakerId?: number;
  /** Part of the suggested range. */
  marked?: boolean;
}

/** Words in their speaker colours; every change of speaker is named, so colour is never the only sign. */
function Run({
  tokens,
  speakers,
  colors,
}: {
  tokens: readonly Token[];
  speakers: readonly Speaker[];
  colors: ReadonlyMap<number, SpeakerColor>;
}) {
  const { t, i18n } = useTranslation();
  return tokens.map((token, index) => {
    const changes = index === 0 || tokens[index - 1]?.speakerId !== token.speakerId;
    return (
      <Fragment key={token.key}>
        {changes && (
          <span lang={i18n.language} dir="ltr" className="mx-1 font-sans text-xs text-fg-muted">
            [
            {token.speakerId === undefined
              ? t("speakerReview.nobody")
              : speakerName(speakers, token.speakerId, i18n.language)}
            ]
          </span>
        )}
        <span className={token.marked ? "bg-mark-passage" : undefined}>
          <span
            data-speaker={token.speakerId === undefined ? undefined : colors.get(token.speakerId)}
          >
            {token.text}
          </span>
        </span>{" "}
      </Fragment>
    );
  });
}

export interface SpeakerProposalPreviewProps {
  bookId: number;
  chapter: number;
  /** The words of the suggestion: their verses are shown, they are marked. */
  words: readonly SpeakerProposalWord[];
  /** Level of the German text. */
  level: number;
  /** Cache key of the preview, without the level. */
  queryKey: readonly unknown[];
  load: (signal: AbortSignal) => Promise<SpeakerPreviewData>;
}

/**
 * The verses of a pending suggestion before and after, in the reader colours (preview endpoint), the original words
 * beside the German text. Mounted only when opened, so nothing is loaded for the other rows.
 */
export function SpeakerProposalPreview({
  bookId,
  chapter: chapterNumber,
  words: suggested,
  level,
  queryKey,
  load,
}: SpeakerProposalPreviewProps) {
  const { t } = useTranslation();
  const chapter = { bookId, chapter: chapterNumber };
  const preview = useQuery({
    queryKey: [...queryKey, level],
    queryFn: ({ signal }) => load(signal),
    staleTime: 0,
    retry: false,
  });
  const originals = useChapterOriginals(chapter, true);
  const words = useChapterWords(chapter, level);
  const verses = useMemo(
    () => editorVerses(originals.data?.verses ?? [], words.data ?? []),
    [originals.data, words.data],
  );

  if (preview.isError || originals.isError || words.isError) {
    return (
      <div role="alert" className="flex flex-wrap items-center gap-3">
        <p>{t("speakerReview.previewFailed")}</p>
        <Button
          variant="secondary"
          size="sm"
          onClick={() => {
            void preview.refetch();
            void originals.refetch();
            void words.refetch();
          }}
        >
          {t("bible.retry")}
        </Button>
      </div>
    );
  }
  if (!preview.data || !originals.data || !words.data) {
    return (
      <p role="status" className="text-fg-muted">
        {t("speakerReview.previewLoading")}
      </p>
    );
  }

  const { before, after } = preview.data;
  // one colour assignment for both sides, so that a speaker keeps the colour
  const all = new Map([...before.speakers, ...after.speakers].map((s) => [s.id, s]));
  const speaking = new Set([...speakingIds(before), ...speakingIds(after)]);
  const speakers = [...all.values()];
  const colors = assignSpeakerColors(speakers.filter((s) => speaking.has(s.id)));
  const marked = new Set(suggested.map((w) => `${w.verse}:${w.position}:${w.occurrence ?? 0}`));
  const hebrew = originals.data.language === "hebrew";
  const asked = suggested.map((w) => w.verse);
  const first = Math.min(...asked);
  const last = Math.max(...asked);
  const numbers = [...verses.keys()].filter((n) => n >= first && n <= last).sort((a, b) => a - b);

  const side = (data: GetSpeakerChapterResponse, key: "before" | "after") => {
    const originalId = originalSpeakerIds(data);
    return (
      <section aria-label={t(`speakerReview.${key}`)} className="flex flex-col gap-1">
        <h4 className="font-medium">{t(`speakerReview.${key}`)}</h4>
        {numbers.map((verse) => (
          <div
            key={verse}
            className="grid gap-x-4 gap-y-1 rounded-md bg-surface p-2 md:grid-cols-2"
          >
            <p
              lang={hebrew ? "he" : "grc"}
              dir={hebrew ? "rtl" : "ltr"}
              className="min-w-0 break-words font-original text-xl leading-relaxed"
            >
              <span className="me-2 font-sans text-sm text-accent">{verse}</span>
              <Run
                speakers={speakers}
                colors={colors}
                tokens={(verses.get(verse) ?? []).map((w) => ({
                  key: w.id,
                  text: w.original,
                  speakerId: originalId(verse, w.position, w.occurrence ?? 0),
                  marked: marked.has(`${verse}:${w.position}:${w.occurrence ?? 0}`),
                }))}
              />
            </p>
            <p lang="de" className="min-w-0 break-words font-scripture text-lg leading-relaxed">
              <Run
                speakers={speakers}
                colors={colors}
                tokens={(words.data?.find((v) => v.verse === verse)?.words ?? []).map(
                  (w, index) => ({
                    key: index,
                    text: w.text,
                    speakerId: data.german.find(
                      (r) =>
                        w.position !== undefined &&
                        r.verse === verse &&
                        r.from <= w.position &&
                        w.position <= r.to,
                    )?.speakerId,
                  }),
                )}
              />
            </p>
          </div>
        ))}
      </section>
    );
  };

  return (
    <div data-speakers="all" className="flex flex-col gap-3">
      {side(before, "before")}
      {side(after, "after")}
    </div>
  );
}
