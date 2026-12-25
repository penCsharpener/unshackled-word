import { useTranslation } from "react-i18next";
import { useBibleStructure } from "@/lib/bible/queries";
import { formatChapterList } from "@/lib/printLayouts/chapterList";
import type { PrintLayout } from "@/lib/printLayouts/types";

/** Every field of an edition, read only. */
export function LayoutDetails({ layout }: { layout: PrintLayout }) {
  const { t, i18n } = useTranslation();
  const yesNo = (value: boolean) => t(value ? "printLayouts.yes" : "printLayouts.no");
  const books = useBibleStructure().data;
  const rows: [string, string][] = [
    ["isbns", layout.isbns.join(", ") || t("printLayouts.noIsbn")],
    ["firstPage", String(layout.firstPage)],
    ["lastPage", String(layout.lastPage)],
    ["columnsPerPage", String(layout.columnsPerPage)],
    ["linesPerColumn", String(layout.linesPerColumn)],
    ["columnWidth", layout.columnWidthEm.toLocaleString(i18n.language)],
    ["versePerLine", yesNo(layout.versePerLine)],
    [
      "versePerLineChapters",
      layout.versePerLineChapters
        ? formatChapterList(layout.versePerLineChapters, books ?? [], i18n.language)
        : t("printLayouts.noChapters"),
    ],
    ["chapterInMargin", yesNo(layout.chapterInMargin)],
    ["indentParagraphs", yesNo(layout.indentParagraphs)],
    ["bookStart", t(`printLayouts.bookStarts.${layout.bookStart}`)],
    ["evenPagesLeft", yesNo(layout.evenPagesLeft)],
    ["openEstimatedPages", yesNo(layout.openEstimatedPages)],
  ];
  return (
    <dl className="grid gap-x-4 gap-y-1 text-sm md:grid-cols-2">
      {rows.map(([key, value]) => (
        <div key={key} className="contents">
          <dt className="text-fg-muted max-md:mt-2">{t(`printLayouts.fields.${key}`)}</dt>
          <dd className="break-words">{value}</dd>
        </div>
      ))}
    </dl>
  );
}
