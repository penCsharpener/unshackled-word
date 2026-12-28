import { useTranslation } from "react-i18next";
import { StatusBadge } from "@/components/StatusBadge";
import type { ColorLayer } from "@/lib/colorLayers/types";

/** Who made the layer and how much it holds; a hidden one says so (only its creator and maintainers get it). */
export function LayerFacts({ layer }: { layer: ColorLayer }) {
  const { t } = useTranslation();
  const author = layer.imported
    ? t("colorLayers.imported")
    : layer.mine
      ? t("colorLayers.byYou")
      : layer.authorName && t("colorLayers.by", { name: layer.authorName });
  const facts = [
    author,
    t("colorLayers.spans", { count: layer.spanCount }),
    t("colorLayers.rules", { count: layer.bulkTagCount }),
  ];
  return (
    <div className="flex max-w-full flex-wrap items-center gap-2 text-sm text-fg-muted">
      <span className="min-w-0 break-words">{facts.filter(Boolean).join(" · ")}</span>
      {layer.hidden && (
        <StatusBadge tone="warning" title={layer.hiddenReason}>
          {t("colorLayers.hidden")}
        </StatusBadge>
      )}
    </div>
  );
}
