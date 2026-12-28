import { memo } from "react";
import { useTranslation } from "react-i18next";
import type { ColorStyle } from "@/lib/colorLayers/types";
import { Button } from "./Button";
import { ColorStyleSample } from "./ColorStyleSample";

export interface ColorLayerLegendProps {
  /** Name of the layer; missing while it is loading. */
  name?: string;
  /** The styles that occur in the chapter, in the order of the layer. */
  styles: readonly ColorStyle[];
  status: "loading" | "ready" | "error";
  onRetry: () => void;
}

/** The legend of a colour layer (roadmap 0044): what each style of the chapter means, as its creator wrote it. */
export const ColorLayerLegend = memo(function ColorLayerLegend({
  name,
  styles,
  status,
  onRetry,
}: ColorLayerLegendProps) {
  const { t } = useTranslation();
  return (
    <section aria-label={t("bible.colorTags.legend")} className="color-legend">
      {name && <p className="font-semibold break-words">{name}</p>}
      {status === "error" && (
        <div role="alert" className="flex flex-wrap items-center gap-3">
          <p>{t("bible.colorTags.error")}</p>
          <Button variant="secondary" size="sm" onClick={onRetry}>
            {t("bible.retry")}
          </Button>
        </div>
      )}
      {status === "loading" && (
        <p aria-busy="true" role="status" className="text-fg-muted">
          {t("bible.colorTags.loading")}
        </p>
      )}
      {status === "ready" && styles.length === 0 && (
        <p className="text-fg-muted">{t("bible.colorTags.none")}</p>
      )}
      {status === "ready" && styles.length > 0 && (
        <ul className="mt-1 flex flex-wrap gap-x-4 gap-y-1.5">
          {styles.map((style) => (
            <li key={style.id} className="flex min-w-0 items-center gap-2">
              <ColorStyleSample marks={style} />
              <span className="break-words">{style.name}</span>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
});
