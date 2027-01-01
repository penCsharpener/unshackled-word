import { memo, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { ProgressBar } from "@/components/ProgressBar";
import { percent } from "@/lib/readings/format";
import type { Reading } from "@/lib/readings/types";

/**
 * "Fortschritt": bar with pages and percent. `children` follow below, which is where the speeds, the forecast and the
 * due date (roadmap 0047.6f) belong.
 */
export const ProgressCard = memo(function ProgressCard({
  reading,
  children,
}: {
  reading: Reading;
  children?: ReactNode;
}) {
  const { t } = useTranslation();
  const { pagesRead, pagesTotal, pagesRemaining } = reading.numbers;
  return (
    <section className="flex flex-col gap-3 rounded-lg border border-border bg-surface p-4">
      <h2 className="text-lg font-semibold">{t("bookReading.progress")}</h2>
      <ProgressBar
        tone="ok"
        value={pagesRead}
        max={pagesTotal}
        label={t("bookReading.pagesRead", { read: pagesRead, count: pagesTotal })}
        valueText={`${percent(reading)} %`}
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
