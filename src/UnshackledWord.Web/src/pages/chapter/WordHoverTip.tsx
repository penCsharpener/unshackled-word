import { memo, useEffect, useId, useState, useSyncExternalStore } from "react";
import { useTranslation } from "react-i18next";
import { WordTipCard, type WordTipPosition, wordTipPosition } from "@/components/WordTipCard";
import { formatMorphology } from "@/lib/bible/morphology";
import { hoveredWordElement } from "@/lib/bible/revealWord";
import { useWordDetail } from "@/lib/bible/wordDetail";
import type { ReaderWordRef, WordSelectionStore } from "@/lib/bible/wordSelection";

/** Hover/focus must rest this long on a word before its detail is loaded and the card opens. */
const HOVER_DELAY_MS = 200;
const LANG = { greek: "grc", hebrew: "he", aramaic: "arc" } as const;

interface Tip {
  target: ReaderWordRef;
  position: WordTipPosition;
}

/** Small card with original, lemma and form at the hovered German word. It owns its state: hovering does not re-render the page. */
export const WordHoverTip = memo(function WordHoverTip({ store }: { store: WordSelectionStore }) {
  const { t } = useTranslation();
  const id = useId();
  // the open word already shows more than the card
  const hovered = useSyncExternalStore(store.subscribe, () => {
    const word = store.hovered();
    return word === store.selected() ? undefined : word;
  });
  const [tip, setTip] = useState<Tip>();
  useEffect(() => {
    if (!hovered) return;
    const timer = setTimeout(() => {
      const element = hoveredWordElement(hovered.key);
      if (!element) return;
      const viewport = { width: window.innerWidth, height: window.innerHeight };
      setTip({
        target: hovered,
        position: wordTipPosition(element.getBoundingClientRect(), viewport),
      });
    }, HOVER_DELAY_MS);
    // the card has a fixed place: once the text moves it would point at another word
    const hide = () => {
      clearTimeout(timer);
      setTip(undefined);
    };
    window.addEventListener("scroll", hide, { passive: true });
    return () => {
      window.removeEventListener("scroll", hide);
      hide();
    };
  }, [hovered]);

  const { data } = useWordDetail(tip?.target.word, tip?.target.verseWords);
  const reading = tip && data?.readings[0];
  const shownKey = reading ? tip.target.key : undefined;
  useEffect(() => {
    const element = shownKey === undefined ? null : hoveredWordElement(shownKey);
    element?.setAttribute("aria-describedby", id);
    return () => element?.removeAttribute("aria-describedby");
  }, [shownKey, id]);

  if (!reading) return null;
  const lang = LANG[reading.language];
  const form = reading.morphology && formatMorphology(reading.morphology, t);
  return (
    <WordTipCard
      id={id}
      position={tip.position}
      original={reading.original}
      lang={lang}
      head={
        <>
          {reading.lemma && (
            <bdi lang={lang} className="font-original text-lg">
              {reading.lemma}
            </bdi>
          )}
          {reading.lemma && form && " · "}
          {form}
        </>
      }
    />
  );
});
