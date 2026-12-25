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
import { Icon } from "@/components/Icon";
import { WordDetail } from "@/components/WordDetail";
import { WordFlyout } from "@/components/WordFlyout";
import { track } from "@/lib/analytics";
import type { ActiveVerseStore } from "@/lib/bible/activeVerse";
import type { FlyoutPlacement } from "@/lib/bible/readerLayout";
import { revealWord, wordElement } from "@/lib/bible/revealWord";
import { type StudySheetStore, useStudySheet } from "@/lib/bible/studySheet";
import { useWordDetail, wordDetailSource } from "@/lib/bible/wordDetail";
import type { ReaderWordRef, WordSelectionStore } from "@/lib/bible/wordSelection";
import { phraseWordIds, withoutPunctuation } from "@/lib/bible/words";
import { ReaderSheet } from "./ReaderSheet";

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
  actions: WordDetailActions;
  canEditMapping: boolean;
  /** No note buttons (the book view until it has notes). */
  noNotes?: boolean;
  /** the word was opened with the keyboard: the detail takes the focus, as it is far away in the tab order */
  takesFocus: RefObject<boolean>;
  /** Study sheet of small screens: its state, the active verse and what the book offers. */
  sheet: StudySheetStore;
  activeVerse: ActiveVerseStore;
  lxxAvailable: boolean;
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
  syntaxAvailable,
  actions,
  noNotes,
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
      syntaxAvailable={syntaxAvailable}
      onClose={actions.close}
      onStepVerse={actions.stepVerse}
      onNote={noNotes ? undefined : actions.note}
    />
  );
}

function OpenWord({
  id,
  store,
  placement,
  chapterLabel,
  actions,
  canEditMapping,
  takesFocus,
  sheet,
  activeVerse,
  lxxAvailable,
  syntaxAvailable,
  open,
  noNotes,
}: WordDetailPanelProps & { open: ReaderWordRef }) {
  const { t } = useTranslation();
  const root = useRef<HTMLDivElement>(null);
  const { view: sheetView } = useStudySheet(sheet);
  const recent = useSyncExternalStore(store.subscribe, store.recent);
  const detail = useWordDetail(open.word, open.verseWords);

  useLayoutEffect(
    () => store.setPhrase(open.key, phraseWordIds(detail.data)),
    [store, open.key, detail.data],
  );
  // biome-ignore lint/correctness/useExhaustiveDependencies: another place or height of the detail can hide the word too
  useLayoutEffect(() => {
    const element = wordElement(open.key);
    if (element) revealWord(element);
  }, [open.key, placement, sheetView]);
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
  const noteAction = !noNotes && (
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
        syntaxAvailable={syntaxAvailable}
        word={content}
        onClose={actions.close}
        onStepVerse={actions.stepVerse}
        onNote={noNotes ? undefined : actions.note}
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
