import { memo, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { ProgressBar } from "@/components/ProgressBar";
import { percent } from "@/lib/readings/format";
import type { ReadingNumbers } from "@/lib/readings/types";

/**
 * "Fortschritt" of a book or a study goal: bar with pages and percent. `children` follow below, which is where the
 * speeds, the forecast and the due date belong.
 */
export const ProgressCard = memo(function ProgressCard({
  numbers,
  children,
}: {
  numbers: ReadingNumbers;
  children?: ReactNode;
}) {
  const { t } = useTranslation();
  const { pagesRead, pagesTotal, pagesRemaining } = numbers;
  return (
    <section className="flex flex-col gap-3 rounded-lg border border-border bg-surface p-4">
      <h2 className="text-lg font-semibold">{t("bookReading.progress")}</h2>
      <ProgressBar
        tone="ok"
        value={pagesRead}
        max={pagesTotal}
        label={t("bookReading.pagesRead", { read: pagesRead, count: pagesTotal })}
        valueText={`${percent(numbers)} %`}
      />
      <p className="text-sm text-fg-muted">
        {pagesRemaining > 0
          ? t("bookReading.remaining", { count: pagesRemaining })
          : t("bookReading.nothingLeft")}
      </p>
      {children}
    </section>
  );
});
