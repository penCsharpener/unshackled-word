import { type ReactNode, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { ReportList } from "@/components/ReportList";

const STEP = 50;

/** A `ReportList` that shows 50 entries and 50 more with every "Weitere anzeigen": a file can hold thousands. */
export function PagedList<T>({
  label,
  items,
  row,
  defaultOpen = false,
}: {
  label: string;
  items: readonly T[];
  row: (item: T, index: number) => { key: string; content: ReactNode };
  defaultOpen?: boolean;
}) {
  const { t } = useTranslation();
  const [shown, setShown] = useState(STEP);
  return (
    <ReportList
      touch
      defaultOpen={defaultOpen}
      label={label}
      list={{ total: items.length, items: items.slice(0, shown).map(row) }}
      moreText={() => (
        <Button
          size="sm"
          className="pointer-coarse:min-h-11"
          onClick={() => setShown((count) => count + STEP)}
        >
          {t("fileTransfer.more")}
        </Button>
      )}
    />
  );
}
