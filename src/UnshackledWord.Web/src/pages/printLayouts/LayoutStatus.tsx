import { useTranslation } from "react-i18next";
import { ProgressBar } from "@/components/ProgressBar";
import { type PrintLayout, pageCount } from "@/lib/printLayouts/types";

/** "0 von 1.312 Seiten" with its bar. */
export function RecordedProgress({ layout }: { layout: PrintLayout }) {
  const { t, i18n } = useTranslation();
  const total = pageCount(layout);
  return (
    <ProgressBar
      value={layout.recordedPages}
      max={total}
      label={t("printLayouts.recorded")}
      valueText={t("printLayouts.recordedOf", {
        done: layout.recordedPages.toLocaleString(i18n.language),
        total: total.toLocaleString(i18n.language),
      })}
    />
  );
}

/** What a proposed or rejected edition means, with the maintainer's reason; nothing for an active one. */
export function StateNote({ layout }: { layout: PrintLayout }) {
  const { t } = useTranslation();
  if (layout.state === "active") return null;
  const own = layout.own ? "Own" : "";
  return (
    <p className="text-sm text-fg-muted">
      {t(`printLayouts.stateNote.${layout.state}${own}`)}
      {layout.state === "rejected" && layout.reason
        ? ` ${t("printLayouts.stateNote.reason", { reason: layout.reason })}`
        : null}
    </p>
  );
}
