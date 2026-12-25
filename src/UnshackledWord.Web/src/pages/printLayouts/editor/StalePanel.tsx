import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { type PrintPageData, wordKeyOf } from "@/lib/printLayouts/page";

export interface StalePanelProps {
  current: PrintPageData;
  wordName: (key: number) => string;
  columnName: (column: number) => string;
  onLoad: () => void;
  onKeep: () => void;
}

/** Somebody saved the page in between: what is stored now, and the user decides. Nothing is written by either button. */
export function StalePanel({ current, wordName, columnName, onLoad, onKeep }: StalePanelProps) {
  const { t } = useTranslation();
  const starts = [
    ...current.columns.map((c) => ({ start: c, name: columnName(c.column) })),
    ...(current.nextPage ? [{ start: current.nextPage, name: t("printPage.tool.next") }] : []),
  ];
  return (
    <div role="alert" className="flex flex-col gap-2 rounded-md border border-accent p-3 text-sm">
      <p className="font-semibold text-accent">{t("printPage.errors.stale")}</p>
      <p>{t("printPage.stale.now")}</p>
      <ul className="list-disc pl-5">
        {starts.map(({ start, name }) => (
          <li key={name}>
            {name}: {wordName(wordKeyOf(start))}
            {start.estimated && ` (${t("printPage.estimated")})`}
          </li>
        ))}
        <li>
          {t("printPage.lineCount")}: {current.lineCount ?? t("printPage.stale.full")}
        </li>
        <li>{t("printPage.paragraphs", { count: current.breaks.length })}</li>
      </ul>
      <div className="flex flex-wrap gap-2">
        <Button size="sm" onClick={onLoad}>
          {t("printPage.stale.load")}
        </Button>
        <Button size="sm" onClick={onKeep}>
          {t("printPage.stale.keep")}
        </Button>
      </div>
    </div>
  );
}
