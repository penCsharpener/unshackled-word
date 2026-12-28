import {
  type DragEvent,
  type FocusEvent,
  type MouseEvent,
  memo,
  type PointerEvent,
  useSyncExternalStore,
} from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import type { SpeakerStore } from "@/lib/bible/speakers";
import type { WordToken } from "@/lib/bible/types";
import type { WordMark, WordSelectionStore } from "@/lib/bible/wordSelection";
import { hasWordDetail } from "@/lib/bible/wordSelection";
import { wordKey } from "@/lib/bible/words";
import type { ColorTagStore } from "@/lib/colorLayers/store";
import type { WordPoint } from "@/lib/notes/selection";

/**
 * Marking that the page decides: `drop` = a dragged reference is above the word, `note` = selected for a note, `linked` =
 * belongs to what is hovered in a panel, `search` = hit of the marked search.
 */
export type PageMark = "drop" | "note" | "linked" | "search";

/** Handlers of the page; stable functions (`useStableCallbacks`), otherwise every word re-renders with the page. */
export interface ReaderWordEvents {
  click: (event: MouseEvent<HTMLElement>, point: WordPoint, word: WordToken) => void;
  pointerDown: (event: PointerEvent, point: WordPoint) => void;
  pointerMove: (event: PointerEvent) => void;
  pointerEnter: (event: PointerEvent, point: WordPoint) => void;
  /** pointer or keyboard focus is on the word */
  hover: (event: MouseEvent | FocusEvent, key: string) => void;
  unhover: () => void;
  contextMenu: (event: MouseEvent) => void;
  dragOver: (event: DragEvent, point: WordPoint) => void;
  dragLeave: (point: WordPoint) => void;
  drop: (event: DragEvent, point: WordPoint, word: WordToken) => void;
}

export interface ReaderWordProps {
  store: WordSelectionStore;
  speakers: SpeakerStore;
  tags: ColorTagStore;
  events: ReaderWordEvents;
  word: WordToken;
  verse: number;
  index: number;
  pageMark?: PageMark;
  /** the word carries TSK word links (roadmap 0024.5f) */
  carriesLink: boolean;
  /** dragged or selected references can be placed on the word */
  dropTarget: boolean;
  /** id of the word detail, for `aria-controls` of the open word */
  detailId: string;
}

const UNDERLINE = "underline decoration-2 underline-offset-4";
/** Words with TSK word links: a subtle dotted underline in the link token. */
const LINK_CLASSES = `${UNDERLINE} decoration-mark-link decoration-dotted`;
/** Other words with the Strong's number of the open word. */
const STRONGS_CLASSES = `${UNDERLINE} decoration-accent`;

/** The look of a word, the same in the running text and in the book view. */
export function wordClasses(
  page: PageMark | undefined,
  mark: WordMark | undefined,
  carriesLink = false,
): string {
  return `${background(page, mark)} ${mark === "strongs" ? STRONGS_CLASSES : carriesLink ? LINK_CLASSES : ""}`;
}

function background(page: PageMark | undefined, mark: WordMark | undefined): string {
  if (page === "drop") return "bg-mark-link";
  if (page === "note") return "bg-mark-note";
  if (mark === "open" || mark === "phrase") return "bg-mark-same";
  if (page === "linked" || mark === "linked") return "bg-mark-linked";
  if (mark === "same") return "bg-mark-same";
  if (mark === "related") return "bg-mark-related";
  return page === "search" ? "bg-mark-search" : "";
}

/**
 * One German word of the reader. It subscribes to its own mark and speaker colour, so selecting a word or the arrival of
 * the speakers re-renders only the words they touch.
 */
export const ReaderWord = memo(function ReaderWord({
  store,
  speakers,
  tags,
  events,
  word,
  verse,
  index,
  pageMark,
  carriesLink,
  dropTarget,
  detailId,
}: ReaderWordProps) {
  const { t } = useTranslation();
  const key = wordKey(word);
  const mark = useSyncExternalStore(store.subscribe, () => store.markOf(key));
  const speaker = useSyncExternalStore(speakers.subscribe, () => speakers.colorOf(key));
  // bold and italic of a colour tag; all other marks are drawn behind the text
  const letters = useSyncExternalStore(tags.subscribe, () => tags.lettersOf(key));
  const hasDetail = hasWordDetail(word);
  const open = mark === "open";
  const point = { verse, index };
  return (
    <Button
      variant="inline"
      data-speaker={speaker}
      data-word-trigger=""
      data-word-key={key}
      data-elb-word-id={word.revisionWordId === undefined ? word.id : undefined}
      data-selected={pageMark === "note" ? "" : undefined}
      aria-haspopup={hasDetail ? "dialog" : undefined}
      aria-expanded={hasDetail ? open : undefined}
      aria-controls={open ? detailId : undefined}
      aria-label={t("bible.wordDetail.trigger", { word: word.text })}
      onClick={(e) => events.click(e, point, word)}
      onPointerDown={(e) => events.pointerDown(e, point)}
      onPointerMove={events.pointerMove}
      onPointerEnter={(e) => events.pointerEnter(e, point)}
      onContextMenu={events.contextMenu}
      {...(dropTarget && {
        "data-link-drop": "",
        onDragOver: (e: DragEvent) => events.dragOver(e, point),
        onDragLeave: () => events.dragLeave(point),
        onDrop: (e: DragEvent) => events.drop(e, point, word),
      })}
      {...(hasDetail &&
        word.senses.length > 0 && {
          onMouseEnter: (e: MouseEvent) => events.hover(e, key),
          onMouseLeave: events.unhover,
          onFocus: (e: FocusEvent) => events.hover(e, key),
          onBlur: events.unhover,
        })}
      data-tsk-link={carriesLink ? "" : undefined}
      className={
        letters
          ? `${wordClasses(pageMark, mark, carriesLink)} ${letters}`
          : wordClasses(pageMark, mark, carriesLink)
      }
    >
      {word.text}
    </Button>
  );
});
