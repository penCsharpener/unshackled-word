import { useTranslation } from "react-i18next";
import { StatusBadge, type StatusTone } from "@/components/StatusBadge";
import type { PrintLayoutState } from "@/lib/printLayouts/types";

const TONES: Record<PrintLayoutState, StatusTone> = {
  active: "ok",
  proposed: "info",
  rejected: "error",
};

export function LayoutStateBadge({ state }: { state: PrintLayoutState }) {
  const { t } = useTranslation();
  return <StatusBadge tone={TONES[state]}>{t(`printLayouts.state.${state}`)}</StatusBadge>;
}
