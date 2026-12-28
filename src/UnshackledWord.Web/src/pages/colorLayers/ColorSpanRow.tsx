import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/components/Button";
import { ColorStyleSample } from "@/components/ColorStyleSample";
import { Select } from "@/components/Select";
import { chapterPath } from "@/lib/bible/books";
import type { ColorSpanItem, ColorStyle } from "@/lib/colorLayers/types";
import { useColorTagWrites } from "@/lib/colorLayers/writes";

export interface ColorSpanRowProps {
  layerId: number;
  item: ColorSpanItem;
  /** The styles of the layer; keep the array stable. */
  styles: readonly ColorStyle[];
  bookName: string;
  level: number;
  /** Only the creator gets the controls. */
  editable: boolean;
}

/** One reader tag: its place, the German words in their style, "Stil ändern" and "Entfernen" (roadmap 0044.6f). */
export const ColorSpanRow = memo(function ColorSpanRow({
  layerId,
  item,
  styles,
  bookName,
  level,
  editable,
}: ColorSpanRowProps) {
  const { t } = useTranslation();
  const writes = useColorTagWrites({ bookId: item.bibleBookId, chapter: item.chapter }, level);
  const first = item.german[0];
  const last = item.german.at(-1);
  const verses =
    first && last
      ? first.verse === last.verse
        ? `${first.verse}`
        : `${first.verse}–${last.verse}`
      : "";
  const reference = verses
    ? t("colorLayers.tags.reference", { book: bookName, chapter: item.chapter, verses })
    : `${bookName} ${item.chapter}`;
  const style = styles.find((other) => other.id === item.styleId);
  const path = chapterPath({ bookId: item.bibleBookId, chapter: item.chapter });
  return (
    <li className="flex flex-wrap items-center gap-x-4 gap-y-2 rounded-lg border border-border bg-surface p-4">
      <div className="min-w-0 flex-1 basis-60">
        <Link
          to={first ? `${path}#v${first.verse}` : path}
          className="text-sm text-accent hover:underline"
        >
          {reference}
        </Link>
        <p className="break-words">
          {style && item.text ? <ColorStyleSample marks={style} text={item.text} /> : item.text}
        </p>
        {item.stale && <p className="text-sm text-accent">{t("colorLayers.tags.staleTag")}</p>}
      </div>
      {editable && (
        <div className="flex flex-wrap items-center gap-2">
          <Select
            size="sm"
            labelHidden
            label={t("colorLayers.tags.styleOf", { reference })}
            value={String(item.styleId)}
            options={styles.map((other) => ({ value: String(other.id), label: other.name }))}
            onChange={(value) => void writes.restyle(layerId, item.spanId, Number(value))}
          />
          <Button
            size="sm"
            aria-label={t("colorLayers.tags.removeNamed", { reference })}
            onClick={() => void writes.remove(layerId, item.spanId, item)}
          >
            {t("bible.colorTags.remove")}
          </Button>
        </div>
      )}
    </li>
  );
});
