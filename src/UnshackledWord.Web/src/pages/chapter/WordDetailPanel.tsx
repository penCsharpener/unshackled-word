import {
  memo,
  type RefObject,
  useEffect,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
  useSyncExternalStore,
} from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Icon } from "@/components/Icon";
import { StudySheet, type StudySheetView } from "@/components/StudySheet";
import { WordDetail } from "@/components/WordDetail";
import { WordFlyout } from "@/components/WordFlyout";
import { track } from "@/lib/analytics";
import type { FlyoutPlacement } from "@/lib/bible/readerLayout";
import { revealWord, wordElement } from "@/lib/bible/revealWord";
import { useWordDetail, wordDetailSource } from "@/lib/bible/wordDetail";
import type { ReaderWordRef, WordSelectionStore } from "@/lib/bible/wordSelection";
import { phraseWordIds, withoutPunctuation } from "@/lib/bible/words";

/** What the page does for the word detail; stable functions (`useStableCallbacks`). */
export interface WordDetailActions {
  close: () => void;
  step: (step: -1 | 1) => void;
  note: (verse: number) => void;
  editMapping: (word: ReaderWordRef) => void;
}

export interface WordDetailPanelProps {
  id: string;
  store: WordSelectionStore;
  placement: FlyoutPlacement;
  /** e.g. "Philipper 4" */
  chapterLabel: string;
  actions: WordDetailActions;
  canEditMapping: boolean;
  /** the word was opened with the keyboard: the detail takes the focus, as it is far away in the tab order */
  takesFocus: RefObject<boolean>;
}

/** Shows the open word of the store in the fly-out or, on small screens, in the study sheet. */
export const WordDetailPanel = memo(function WordDetailPanel(props: WordDetailPanelProps) {
  const open = useSyncExternalStore(props.store.subscribe, props.store.selected);
  return open ? <OpenWord {...props} open={open} /> : null;
});

function OpenWord({
  id,
  store,
  placement,
  chapterLabel,
  actions,
  canEditMapping,
  takesFocus,
  open,
}: WordDetailPanelProps & { open: ReaderWordRef }) {
  const { t } = useTranslation();
  const root = useRef<HTMLDivElement>(null);
  const [sheetView, setSheetView] = useState<StudySheetView>("peek");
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
  const shell = {
    id,
    ref: root,
    label: t("bible.wordDetail.dialogLabel", { word: withoutPunctuation(open.word.text) }),
    title: `${chapterLabel},${open.verse}`,
    onClose: actions.close,
    actions: (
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
    ),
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
      <StudySheet
        {...shell}
        view={sheetView}
        onViewChange={setSheetView}
        tabs={[{ key: "word", label: t("bible.studySheet.word") }]}
        activeTab="word"
        onTabChange={() => {}}
      >
        {content}
      </StudySheet>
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
