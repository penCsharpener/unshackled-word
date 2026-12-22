import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Icon } from "@/components/Icon";
import { type ActiveVerseStore, useIsActiveVerse } from "@/lib/bible/activeVerse";
import { VERSE_NUMBER_CLASS } from "@/lib/bible/verseNumberStyle";

export interface VerseSelectProps {
  store: ActiveVerseStore;
  verse: number;
  /** stable */
  onSelect: (verse: number) => void;
}

/** The verse number while reading progress is off, in the look of `ReadingVerseNumber`: it makes its verse the active one. */
export const VerseNumber = memo(function VerseNumber({ store, verse, onSelect }: VerseSelectProps) {
  const { t } = useTranslation();
  const active = useIsActiveVerse(store, verse);
  return (
    <Button
      variant="inline"
      aria-current={active ? "true" : undefined}
      aria-label={t("bible.activeVerse.number", { verse })}
      title={t("bible.activeVerse.select")}
      className={`${VERSE_NUMBER_CLASS} top-0 left-0.5 text-fg-muted hover:bg-surface-muted`}
      onClick={() => onSelect(verse)}
    >
      {verse}
    </Button>
  );
});

/** Verse action "Vers wählen". Needs a pointer that can hover: on touch the icons show on the active verse only. */
export const VerseSelectAction = memo(function VerseSelectAction({
  store,
  verse,
  onSelect,
}: VerseSelectProps) {
  const { t } = useTranslation();
  const active = useIsActiveVerse(store, verse);
  return (
    <Button
      variant="ghost"
      size="sm"
      className={`map-trigger pointer-coarse:hidden ${active ? "text-accent" : ""}`}
      aria-current={active ? "true" : undefined}
      aria-label={t("bible.activeVerse.selectVerse", { verse })}
      title={t("bible.activeVerse.select")}
      onClick={() => onSelect(verse)}
    >
      <Icon name="target" size="md" />
    </Button>
  );
});
