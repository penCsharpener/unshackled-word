import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { type KeyboardEvent, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { ApiError } from "@/lib/api";
import { bibleApi } from "@/lib/bible/api";
import { bookName } from "@/lib/bible/books";
import { useBibleStructure, useChapterWords } from "@/lib/bible/queries";
import { useChapterOriginals } from "@/lib/bible/sidePanel";
import { assignSpeakerColors } from "@/lib/bible/speakerColors";
import {
  clickWord,
  type DraftSelection,
  editorVerses,
  selectedWords,
  tagRange,
  verseSelection,
} from "@/lib/bible/speakerDraft";
import {
  chapterSpeakerColors,
  originalSpeakerIds,
  speakerKeys,
  speakingIds,
  useChapterSpeakers,
} from "@/lib/bible/speakers";
import type {
  ChapterRef,
  GetSpeakerChapterResponse,
  SaveSpeakerTagsRequest,
  SpeakerSuggestionAnswer,
  SpeakerTagRange,
} from "@/lib/bible/types";
import { OwnSpeakerProposals } from "./OwnSpeakerProposals";
import { type SpeakerChoice, SpeakerPicker } from "./SpeakerPicker";
import { SpeakerVerse } from "./SpeakerVerse";

/** `user` sends suggestions (roadmap 0041.7f), `maintainer` writes. */
export type SpeakerEditorRole = "maintainer" | "user";

export interface SpeakerEditorProps {
  chapter: ChapterRef;
  /** The verse the editor was opened at. */
  verse: number;
  /** Level of the German text the reader shows. */
  level: number;
  role: SpeakerEditorRole;
  /** stable or not: the editor does not memoise on it */
  onClose: () => void;
}

/** "Auswahl: …" stays short for long speeches. */
const SHOWN_WORDS = 6;

const isStale = (error: unknown) => error instanceof ApiError && error.status === 409;

function failureKey(error: unknown) {
  if (error instanceof ApiError && error.status === 403) return "bible.speakers.edit.forbidden";
  // the server has no code for it: the message of `SpeakerProposalService.NothingToChange`
  if (error instanceof ApiError && error.status === 400 && error.body.includes("change nothing")) {
    return "bible.speakers.edit.nothing";
  }
  return "bible.speakers.edit.failed";
}

/**
 * Sets who speaks a range of original words of the chapter (roadmap 0041.6f). Holds the draft and all requests, so neither
 * the page nor the words of the reader render while it is used; a save writes the answer into the speaker query of the
 * chapter, which the reader shows.
 */
export function SpeakerEditor({ chapter, verse, level, role, onClose }: SpeakerEditorProps) {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const rootRef = useRef<HTMLElement>(null);
  const books = useBibleStructure().data;
  const originals = useChapterOriginals(chapter, true);
  const words = useChapterWords(chapter, level);
  const speakers = useChapterSpeakers(chapter, level, true);
  const data = speakers.data;

  const [range, setRange] = useState({ from: verse, to: verse });
  const [selection, setSelection] = useState<DraftSelection>({});
  const [choice, setChoice] = useState<SpeakerChoice>();
  const [done, setDone] = useState<"saved" | "resetDone" | "suggested" | "withdrawn">();
  const suggests = role === "user";

  const verses = useMemo(
    () => editorVerses(originals.data?.verses ?? [], words.data ?? []),
    [originals.data, words.data],
  );
  const numbers = useMemo(() => [...verses.keys()].sort((a, b) => a - b), [verses]);
  const germanByVerse = useMemo(
    () => new Map(words.data?.map((v) => [v.verse, v.words])),
    [words.data],
  );
  const germanTexts = useMemo(
    () => new Map(words.data?.map((v) => [v.verse, v.words.map((w) => w.text)])),
    [words.data],
  );

  const target = tagRange(selection, verses, {
    bibleBookId: chapter.bookId,
    chapter: chapter.chapter,
    level,
    tagVersion: data?.tagVersion,
  });
  const body: SaveSpeakerTagsRequest | undefined =
    target && choice !== undefined
      ? {
          ...target,
          ...(choice === "narrator" ? { narrator: true as const } : { speakerId: choice.id }),
        }
      : undefined;

  /** After a write: the reader shows the answer; other cached chapters and levels are fetched again when shown. */
  function apply(answer: GetSpeakerChapterResponse, sent: SpeakerTagRange) {
    const key = speakerKeys.chapter(sent.bibleBookId, sent.chapter, sent.level);
    queryClient.setQueryData(key, answer);
    void queryClient.invalidateQueries({
      queryKey: ["speakers", "chapter"],
      predicate: (query) => query.queryKey.join() !== key.join(),
    });
    void queryClient.invalidateQueries({ queryKey: speakerKeys.open });
    void queryClient.invalidateQueries({ queryKey: speakerKeys.review });
  }
  /** A write of the maintainer is shown; a suggestion changes no colour. */
  function written(
    answer: SpeakerSuggestionAnswer,
    sent: SpeakerTagRange,
    message: "saved" | "resetDone",
  ) {
    if (suggests) {
      void queryClient.invalidateQueries({ queryKey: ["speakers", "proposals", "mine"] });
      finished("proposal" in answer ? "suggested" : "withdrawn");
    } else {
      apply(answer as GetSpeakerChapterResponse, sent);
      finished(message);
    }
  }
  function finished(message: NonNullable<typeof done>) {
    const id = selection.first && verses.get(selection.first.verse)?.[selection.first.index]?.id;
    setSelection({});
    setChoice(undefined);
    setDone(message);
    // the button that had the focus is disabled now
    rootRef.current?.querySelector<HTMLElement>(`[data-editor-word="${id}"]`)?.focus();
  }
  const save = useMutation({
    mutationFn: (sent: SaveSpeakerTagsRequest): Promise<SpeakerSuggestionAnswer> =>
      suggests ? bibleApi.suggestSpeaker(sent) : bibleApi.saveSpeakerTags(sent),
    onSuccess: (answer, sent) => written(answer, sent, "saved"),
  });
  const reset = useMutation({
    mutationFn: (sent: SpeakerTagRange): Promise<SpeakerSuggestionAnswer> =>
      suggests ? bibleApi.suggestSpeakerReset(sent) : bibleApi.resetSpeakerTags(sent),
    onSuccess: (answer, sent) => written(answer, sent, "resetDone"),
  });
  const pending = save.isPending || reset.isPending;
  const preview = useQuery({
    queryKey: ["speakerPreview", body],
    queryFn: ({ signal }) => bibleApi.saveSpeakerTags(body as SaveSpeakerTagsRequest, true, signal),
    enabled: body !== undefined,
    staleTime: Number.POSITIVE_INFINITY,
    gcTime: 0,
    retry: false,
  });
  const stale = [save.error, reset.error, preview.error].some(isStale);
  const writeError = save.error ?? reset.error;

  const { reset: clearSave } = save;
  const { reset: clearReset } = reset;
  const clearErrors = useCallback(() => {
    clearSave();
    clearReset();
  }, [clearSave, clearReset]);
  const busy = useRef(false);
  busy.current = pending;
  const onWord = useCallback(
    (clicked: number, index: number) => {
      // the draft belongs to the request on its way
      if (busy.current) return;
      clearErrors();
      setDone(undefined);
      setSelection((current) => clickWord(current, { verse: clicked, index }));
    },
    [clearErrors],
  );

  async function reload() {
    await speakers.refetch();
    queryClient.removeQueries({ queryKey: ["speakerPreview"] });
    clearErrors();
  }

  // colours: of the preview, else of the chapter with the chosen speaker
  const shown = preview.data ?? data;
  const chosen = choice !== undefined && choice !== "narrator" ? choice : undefined;
  const colors = useMemo(() => {
    if (preview.data) return chapterSpeakerColors(preview.data);
    const speaking = data ? speakingIds(data) : new Set<number>();
    const listed = data?.speakers.filter((s) => speaking.has(s.id)) ?? [];
    return assignSpeakerColors(chosen && !speaking.has(chosen.id) ? [...listed, chosen] : listed);
  }, [preview.data, data, chosen]);
  const originalIdAt = useMemo(() => originalSpeakerIds(data), [data]);
  const colorOf = (id: number | undefined) => (id === undefined ? "" : (colors.get(id) ?? ""));
  const offered = useMemo(() => {
    const speaking = data ? speakingIds(data) : new Set<number>();
    return data?.speakers.filter((s) => speaking.has(s.id)) ?? [];
  }, [data]);

  const ready = originals.data !== undefined && words.data !== undefined && data !== undefined;
  const failed = originals.isError || words.isError || speakers.isError;
  const focused = useRef(false);
  useEffect(() => {
    if (!ready || focused.current) return;
    focused.current = true;
    rootRef.current
      ?.querySelector<HTMLElement>(`[data-editor-verse="${verse}"] [data-editor-word]`)
      ?.focus({ preventScroll: true });
  }, [ready, verse]);

  function closeOnEscape(event: KeyboardEvent) {
    if (event.key !== "Escape" || event.defaultPrevented) return;
    event.preventDefault();
    if (selection.first) setSelection({});
    else onClose();
  }

  const book = books?.find((b) => b.id === chapter.bookId);
  const reference = `${book ? bookName(book, i18n.language) : ""} ${chapter.chapter},${range.from}${range.to === range.from ? "" : `–${range.to}`}`;
  const picked = selectedWords(selection, verses).map((w) => w.original);
  const pickedText =
    picked.length > SHOWN_WORDS
      ? [...picked.slice(0, 3), "…", ...picked.slice(-2)].join(" ")
      : picked.join(" ");
  const before = numbers.filter((n) => n < range.from).at(-1);
  const after = numbers.find((n) => n > range.to);
  const hebrew = originals.data?.language === "hebrew";

  return (
    <section
      ref={rootRef}
      data-speaker-editor=""
      aria-label={t("bible.speakers.edit.title")}
      lang={i18n.language}
      onKeyDown={closeOnEscape}
      className="speaker-editor my-3 divide-y divide-border rounded-lg border border-border bg-surface font-sans text-base leading-normal text-fg"
    >
      <div className="flex items-center gap-2 px-3 py-1">
        <h2 className="font-medium">{t("bible.speakers.edit.title")}</h2>
        <span className="ms-auto text-end text-sm text-fg-muted">{reference}</span>
        <Button
          variant="ghost"
          size="sm"
          aria-label={t("bible.speakers.edit.close")}
          onClick={onClose}
        >
          ✕
        </Button>
      </div>
      {!ready && !failed && (
        <p role="status" className="px-3 py-2 text-sm text-fg-muted">
          {t("bible.speakers.edit.loading")}
        </p>
      )}
      {failed && (
        <div role="alert" className="flex flex-wrap items-center gap-4 px-3 py-2 text-sm">
          <p>{t("bible.speakers.edit.loadError")}</p>
          <Button
            variant="secondary"
            size="sm"
            onClick={() => {
              void originals.refetch();
              void words.refetch();
              void speakers.refetch();
            }}
          >
            {t("bible.retry")}
          </Button>
        </div>
      )}
      {ready && (
        <>
          <div className="flex flex-wrap items-center gap-x-3 gap-y-1 bg-surface-muted px-3 py-2 text-sm">
            <p aria-live="polite" className="min-w-0 break-words">
              {!selection.first ? (
                t("bible.speakers.edit.first")
              ) : !selection.last ? (
                t("bible.speakers.edit.last")
              ) : (
                <>
                  {t("bible.speakers.edit.selection", { words: "" })}
                  <bdi lang={hebrew ? "he" : "grc"} className="font-original text-lg">
                    {pickedText}
                  </bdi>
                </>
              )}
            </p>
            {selection.first && (
              <Button
                variant="ghost"
                size="sm"
                onClick={() => {
                  setSelection({});
                  clearErrors();
                  rootRef.current?.querySelector<HTMLElement>("[data-editor-word]")?.focus();
                }}
              >
                {t("bible.speakers.edit.again")}
              </Button>
            )}
          </div>
          <div className="flex flex-col gap-2 px-3 py-2">
            {before !== undefined && (
              <div>
                <Button
                  variant="ghost"
                  size="sm"
                  onClick={() => setRange({ ...range, from: before })}
                >
                  {t("bible.speakers.edit.before")}
                </Button>
              </div>
            )}
            {numbers
              .filter((n) => n >= range.from && n <= range.to)
              .map((n) => {
                const list = verses.get(n) ?? [];
                const picks = verseSelection(selection, n, list.length);
                const originalColors = list.map((word, index) => {
                  const selected = picks.from <= index && index <= picks.to;
                  if (selected && choice !== undefined) return colorOf(chosen?.id);
                  return colorOf(originalIdAt(n, word.position, word.occurrence ?? 0));
                });
                const germanColors = (germanByVerse.get(n) ?? []).map(({ position }) =>
                  colorOf(
                    shown?.german.find(
                      (r) =>
                        position !== undefined &&
                        r.verse === n &&
                        r.from <= position &&
                        position <= r.to,
                    )?.speakerId,
                  ),
                );
                return (
                  <SpeakerVerse
                    key={n}
                    verse={n}
                    words={list}
                    german={germanTexts.get(n) ?? NO_TEXTS}
                    originalColors={originalColors.join()}
                    germanColors={germanColors.join()}
                    from={picks.from}
                    to={picks.to}
                    start={picks.start}
                    end={picks.end}
                    preview={choice !== undefined}
                    hebrew={hebrew}
                    onWord={onWord}
                  />
                );
              })}
            {after !== undefined && (
              <div>
                <Button variant="ghost" size="sm" onClick={() => setRange({ ...range, to: after })}>
                  {t("bible.speakers.edit.after")}
                </Button>
              </div>
            )}
            <p className="text-xs text-fg-muted">{t("bible.speakers.edit.hint")}</p>
          </div>
          {suggests && <OwnSpeakerProposals chapter={chapter} from={range.from} to={range.to} />}
          <div className="px-3 py-2">
            <SpeakerPicker
              speakers={offered}
              value={choice}
              onChange={(next) => {
                clearErrors();
                setDone(undefined);
                setChoice(next);
              }}
              canCreate={role === "maintainer"}
            />
          </div>
          <div className="flex flex-wrap items-center gap-2 px-3 py-2">
            <Button
              variant="primary"
              size="sm"
              disabled={!body || stale}
              onClick={() => {
                if (!body || pending) return;
                clearErrors();
                save.mutate(body);
              }}
            >
              {t(`bible.speakers.edit.${suggests ? "suggest" : "save"}`)}
            </Button>
            <Button
              variant="secondary"
              size="sm"
              disabled={!target || stale}
              onClick={() => {
                if (!target || pending) return;
                clearErrors();
                reset.mutate(target);
              }}
            >
              {t("bible.speakers.edit.reset")}
            </Button>
            <p role="status" className="text-sm text-fg-muted">
              {done ? t(`bible.speakers.edit.${done}`) : ""}
            </p>
            {stale && (
              <div className="flex flex-wrap items-center gap-2">
                <FormError message={t("bible.speakers.edit.stale")} />
                <Button variant="secondary" size="sm" onClick={() => void reload()}>
                  {t("bible.speakers.edit.reload")}
                </Button>
              </div>
            )}
            <FormError message={writeError && !stale ? t(failureKey(writeError)) : ""} />
            <FormError
              message={preview.error && !stale ? t("bible.speakers.edit.previewFailed") : ""}
            />
          </div>
        </>
      )}
    </section>
  );
}

const NO_TEXTS: readonly string[] = [];
