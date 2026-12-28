import {
  memo,
  type RefObject,
  useEffect,
  useLayoutEffect,
  useMemo,
  useRef,
  useSyncExternalStore,
} from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { ColorTagLines } from "@/components/ColorTagLines";
import { Icon } from "@/components/Icon";
import { WordDetail } from "@/components/WordDetail";
import { WordFlyout } from "@/components/WordFlyout";
import { track } from "@/lib/analytics";
import type { ActiveVerseStore } from "@/lib/bible/activeVerse";
import type { FlyoutPlacement } from "@/lib/bible/readerLayout";
import { useReaderView } from "@/lib/bible/readerView";
import { revealWord, wordElement } from "@/lib/bible/revealWord";
import { useSpeakerSetting } from "@/lib/bible/speakerSetting";
import { useChapterSpeakers, wordSpeaker } from "@/lib/bible/speakers";
import { type StudySheetStore, useStudySheet } from "@/lib/bible/studySheet";
import type { ChapterRef } from "@/lib/bible/types";
import { useWordDetail, wordDetailSource } from "@/lib/bible/wordDetail";
import type { ReaderWordRef, WordSelectionStore } from "@/lib/bible/wordSelection";
import { phraseWordIds, withoutPunctuation } from "@/lib/bible/words";
import { useActiveColorLayer } from "@/lib/colorLayers/choice";
import { useColorChapter, useColorLayers } from "@/lib/colorLayers/queries";
import { wordTagLines } from "@/lib/colorLayers/wordTags";
import { ReaderSheet } from "./ReaderSheet";
import { WordColorTags } from "./WordColorTags";

/** What the page does for the word detail; stable functions (`useStableCallbacks`). */
export interface WordDetailActions {
  close: () => void;
  step: (step: -1 | 1) => void;
  note: (verse: number) => void;
  editMapping: (word: ReaderWordRef) => void;
  /** Steps the active verse in the study sheet. */
  stepVerse: (step: -1 | 1) => void;
}

export interface WordDetailPanelProps {
  id: string;
  store: WordSelectionStore;
  placement: FlyoutPlacement;
  /** e.g. "Philipper 4" */
  chapterLabel: string;
  /** Where several chapters are shown: the label of the open word's own one, before the address has followed it. Stable. */
  chapterName?: (chapter: number) => string;
  actions: WordDetailActions;
  canEditMapping: boolean;
  /** the word was opened with the keyboard: the detail takes the focus, as it is far away in the tab order */
  takesFocus: RefObject<boolean>;
  /** Study sheet of small screens: its state, the active verse and what the book offers. */
  sheet: StudySheetStore;
  activeVerse: ActiveVerseStore;
  /** Literalness level of the shown words; their speakers are asked for once a word is open. */
  level: number;
  /** Chapter of the open word (`wordKey`); stable. */
  chapterOf: (key: string) => ChapterRef | null;
  lxxAvailable: boolean;
  /** Passed to the sheet: the tool `original` holds German. */
  germanOriginal?: boolean;
  syntaxAvailable: boolean;
}

/**
 * Shows the open word of the store in the fly-out or, on small screens, in the study sheet, which also opens without a
 * word (the dock) and then shows the tools for the active verse.
 */
export const WordDetailPanel = memo(function WordDetailPanel(props: WordDetailPanelProps) {
  const open = useSyncExternalStore(props.store.subscribe, props.store.selected);
  const { docked } = useStudySheet(props.sheet);
  if (open) return <OpenWord {...props} open={open} />;
  if (props.placement === "sheet" && docked) return <DockedSheet {...props} />;
  return null;
});

/** The sheet opened with the dock, without a word. */
function DockedSheet({
  id,
  sheet,
  activeVerse,
  chapterLabel,
  lxxAvailable,
  germanOriginal,
  syntaxAvailable,
  actions,
}: WordDetailPanelProps) {
  const { t } = useTranslation();
  return (
    <ReaderSheet
      id={id}
      label={t("bible.studySheet.tabs")}
      store={sheet}
      activeVerse={activeVerse}
      chapterLabel={chapterLabel}
      lxxAvailable={lxxAvailable}
      germanOriginal={germanOriginal}
      syntaxAvailable={syntaxAvailable}
      onClose={actions.close}
      onStepVerse={actions.stepVerse}
      onNote={actions.note}
    />
  );
}

function OpenWord({
  id,
  store,
  placement,
  chapterLabel: shownChapter,
  chapterName,
  actions,
  canEditMapping,
  takesFocus,
  sheet,
  activeVerse,
  level,
  chapterOf,
  lxxAvailable,
  germanOriginal,
  syntaxAvailable,
  open,
}: WordDetailPanelProps & { open: ReaderWordRef }) {
  const { t, i18n } = useTranslation();
  const root = useRef<HTMLDivElement>(null);
  const { view: sheetView } = useStudySheet(sheet);
  const recent = useSyncExternalStore(store.subscribe, store.recent);
  const detail = useWordDetail(open.word, open.verseWords);
  const speakerSetting = useSpeakerSetting();
  const chapterRef = chapterOf(open.key);
  const chapterLabel = (chapterRef && chapterName?.(chapterRef.chapter)) ?? shownChapter;
  const speakers = useChapterSpeakers(chapterRef, level, true);
  const speaker =
    speakers.data && open.word.position !== undefined
      ? wordSpeaker(speakers.data, open.verse, open.word.position, speakerSetting, i18n.language)
      : undefined;
  // Colour tags of the word (roadmap 0044.5f); the book view shows none yet
  const layerId = useActiveColorLayer();
  const tagged = useReaderView() === "flow" ? layerId : undefined;
  const colorLayers = useColorLayers();
  const colorTags = useColorChapter(tagged, chapterRef, level);
  const taggedLayer = colorLayers.data?.find((l) => l.id === tagged);
  const tagLines =
    tagged !== undefined && open.word.position !== undefined
      ? wordTagLines(
          colorTags.data?.tags ?? [],
          taggedLayer?.styles ?? [],
          open.verse,
          open.word.position,
        )
      : [];
  // biome-ignore lint/correctness/useExhaustiveDependencies: another place or height of the detail can hide the word too
  useLayoutEffect(() => {
    const element = wordElement(open.key);
    if (element) revealWord(element);
  }, [open.key, placement, sheetView, speaker !== undefined]);

  useLayoutEffect(
    () => store.setPhrase(open.key, phraseWordIds(detail.data)),
    [store, open.key, detail.data],
  );
  // another word while the sheet shows a tool: its detail comes first
  // biome-ignore lint/correctness/useExhaustiveDependencies: runs for every newly opened word
  useLayoutEffect(() => {
    if (placement === "sheet") sheet.setTab("word");
  }, [open.key]);
  // biome-ignore lint/correctness/useExhaustiveDependencies: a word opened with Enter while another one is open counts too
  useLayoutEffect(() => {
    if (!takesFocus.current) return;
    takesFocus.current = false;
    root.current?.focus({ preventScroll: true });
  }, [open.key, takesFocus]);

  // counted once per opened word
  const language = detail.data?.readings[0]?.language;
  // biome-ignore lint/correctness/useExhaustiveDependencies: another word of the same language counts again
  useEffect(() => {
    if (language) track("word-detail", { language: language === "greek" ? "grc" : "hbo" });
  }, [open.key, language]);

  const recentWords = useMemo(
    () => recent.map((w) => ({ key: w.key, label: withoutPunctuation(w.word.text) })),
    [recent],
  );
  const noteAction = (
    <Button
      variant="ghost"
      size="sm"
      className="size-10 text-fg-muted"
      aria-label={t("bible.wordDetail.noteVerse")}
      title={t("bible.wordDetail.noteVerse")}
      onClick={() => actions.note(open.verse)}
    >
      <Icon name="noteAdd" size="md" />
    </Button>
  );
  const shell = {
    id,
    ref: root,
    label: t("bible.wordDetail.dialogLabel", { word: withoutPunctuation(open.word.text) }),
    title: `${chapterLabel},${open.verse}`,
    onClose: actions.close,
    actions: noteAction,
  };
  const content = (
    <WordDetail
      word={open.word}
      status={detail.status}
      detail={detail.data}
      speaker={speaker}
      colorTags={
        taggedLayer?.mine && tagLines.length > 0 ? (
          <WordColorTags
            lines={tagLines}
            layer={taggedLayer}
            tags={colorTags.data?.tags ?? []}
            chapter={chapterRef}
            level={level}
          />
        ) : (
          <ColorTagLines lines={tagLines} />
        )
      }
      onRetry={() => void detail.refetch()}
      view={placement === "sheet" && sheetView === "peek" ? "summary" : "full"}
      onStep={actions.step}
      hasPrevious={store.neighbour(-1) !== undefined}
      hasNext={store.neighbour(1) !== undefined}
      onEditMapping={canEditMapping ? () => actions.editMapping(open) : undefined}
      isSample={wordDetailSource === "mock"}
    />
  );
  if (placement === "sheet") {
    return (
      <ReaderSheet
        ref={root}
        id={id}
        label={shell.label}
        store={sheet}
        activeVerse={activeVerse}
        chapterLabel={chapterLabel}
        lxxAvailable={lxxAvailable}
        germanOriginal={germanOriginal}
        syntaxAvailable={syntaxAvailable}
        word={content}
        onClose={actions.close}
        onStepVerse={actions.stepVerse}
        onNote={actions.note}
      />
    );
  }
  return (
    <WordFlyout
      {...shell}
      placement={placement}
      recent={recentWords}
      onRecent={(key) => store.select(key)}
      contentKey={open.key}
    >
      {content}
    </WordFlyout>
  );
}
