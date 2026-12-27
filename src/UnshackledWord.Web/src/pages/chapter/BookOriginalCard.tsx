import { useQuery } from "@tanstack/react-query";
import { memo, useLayoutEffect, useRef, useSyncExternalStore } from "react";
import { useTranslation } from "react-i18next";
import { type WordInfo, WordInfoCard } from "@/components/WordInfoCard";
import { editionVariant, mainEditionCodes } from "@/lib/bible/greekEditions";
import { lxxReference, useLxxWord } from "@/lib/bible/lxx";
import type { OpenOriginal, OriginalCardStore } from "@/lib/bible/originalCard";
import { useGreekEditions } from "@/lib/bible/queries";
import { chapterOriginalsQuery } from "@/lib/bible/sidePanel";
import type { BibleStructureBook } from "@/lib/bible/types";

/** The entry of an LXX word, as the pinned card of the panel "LXX" shows it. */
function useLxxInfo(open: OpenOriginal, books: readonly BibleStructureBook[]): WordInfo {
  const { t, i18n } = useTranslation();
  const { data, isError } = useLxxWord(open.lxx ? open.id : undefined);
  const tag = data?.tag;
  const proposed = tag?.status === "proposed";
  return {
    original: open.text,
    language: "greek",
    ...(tag && {
      lemma: tag.lemma,
      strongs: tag.strongs,
      morphology: tag.morphology,
      gloss: tag.gloss,
      definition: tag.lexicon?.definition,
      definitionSegments: tag.lexicon?.definitionSegments,
    }),
    notes: [
      ...(data ? [lxxReference(data, books, i18n.language)] : []),
      ...(data && !tag ? [t("bible.sidePanel.lxx.untagged")] : []),
      ...(proposed ? [t("bible.sidePanel.lxx.proposalHint")] : []),
      ...(isError ? [t("bible.book.text.wordError")] : []),
    ],
    badge: proposed ? t("bible.sidePanel.lxx.proposal") : undefined,
  };
}

/** The entry of a Hebrew or Greek word that no German word is mapped to, as the panel "Grundtext" shows it. */
function useOriginalInfo(open: OpenOriginal): WordInfo {
  const { t } = useTranslation();
  const { data, isError } = useQuery({
    ...chapterOriginalsQuery(open.bookId, open.chapter),
    enabled: !open.lxx,
  });
  const word = data?.verses
    .find((v) => v.verse === open.verse)
    ?.words.find((w) => w.id === open.id);
  const lexicon = word?.strongs ? data?.lexicon?.[word.strongs] : undefined;
  const { data: catalog } = useGreekEditions(word?.editionCodes !== undefined);
  const variant = editionVariant(word?.editionCodes, mainEditionCodes(catalog));
  return {
    original: word?.original ?? open.text,
    lemma: word?.lemma,
    strongs: word?.strongs,
    morphology: word?.morphology,
    morphologyCode: word?.morphologyCode,
    language: data?.language ?? (open.bookId < 40 ? "hebrew" : "greek"),
    gloss: word?.gloss ?? lexicon?.gloss,
    definition: lexicon?.definition,
    definitionSegments: lexicon?.definitionSegments,
    editionNote:
      variant &&
      t(
        variant.kind === "only"
          ? "bible.wordDetail.editions.markOnly"
          : "bible.wordDetail.editions.markMissing",
        { codes: variant.codes.join(", ") },
      ),
    notes: isError ? [t("bible.book.text.wordError")] : undefined,
  };
}

interface CardProps {
  id: string;
  open: OpenOriginal;
  books: readonly BibleStructureBook[];
  onClose: () => void;
}

function Card({ id, open, books, onClose }: CardProps) {
  const { t } = useTranslation();
  const root = useRef<HTMLElement>(null);
  const lxx = useLxxInfo(open, books);
  const original = useOriginalInfo(open);
  const { element, focus } = open;

  // beside the word, which it never covers; it follows the page when that is scrolled or zoomed
  useLayoutEffect(() => {
    const place = () => {
      const card = root.current;
      if (!card) return;
      const word = element.getBoundingClientRect();
      const below = window.innerHeight - word.bottom;
      const above = word.top > below;
      card.toggleAttribute("data-above", above);
      for (const [name, value] of Object.entries({
        "--card-x": word.left,
        "--card-y": above ? below + word.height : word.bottom,
        "--card-room": above ? word.top : below,
      })) {
        card.style.setProperty(name, `${value}px`);
      }
    };
    place();
    window.addEventListener("scroll", place, { capture: true, passive: true });
    window.addEventListener("resize", place);
    const observer = typeof ResizeObserver === "undefined" ? undefined : new ResizeObserver(place);
    observer?.observe(element);
    return () => {
      window.removeEventListener("scroll", place, { capture: true });
      window.removeEventListener("resize", place);
      observer?.disconnect();
    };
  }, [element]);
  useLayoutEffect(() => {
    if (focus) root.current?.focus({ preventScroll: true });
  }, [focus]);

  return (
    <section
      id={id}
      ref={root}
      tabIndex={-1}
      aria-label={t("bible.book.text.wordDetail", { original: open.text })}
      className="book-original-card"
    >
      <WordInfoCard info={open.lxx ? lxx : original} onClose={onClose} />
    </section>
  );
}

/**
 * The own entry of the clicked original word: of an LXX word, or of one without a German word (all others open the word
 * detail). It stays until it is closed, the page is turned or another word is opened.
 */
export const BookOriginalCard = memo(function BookOriginalCard({
  id,
  store,
  books,
  onClose,
}: {
  id: string;
  store: OriginalCardStore;
  books: readonly BibleStructureBook[];
  /** Stable. */
  onClose: () => void;
}) {
  const open = useSyncExternalStore(store.subscribe, store.opened);
  if (!open) return null;
  return (
    <Card key={`${open.lxx}-${open.id}`} id={id} open={open} books={books} onClose={onClose} />
  );
});
