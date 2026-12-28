import { memo, useEffect, useId, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import type { ColorStyle } from "@/lib/colorLayers/types";
import { Button } from "./Button";
import { ColorStyleSample } from "./ColorStyleSample";
import { Icon } from "./Icon";

export interface ColorLayerLegendProps {
  /** Name of the layer; missing while it is loading. */
  name?: string;
  /** The styles that occur in the chapter, in the order of the layer. */
  styles: readonly ColorStyle[];
  status: "loading" | "ready" | "error";
  onRetry: () => void;
  /** The Septuagint is shown and has only our few confirmed links, so most of its words stay without a mark. */
  fewLxxLinks?: boolean;
  /** `bar`: a button in the page bar of the book that opens the legend upwards, so the bar keeps its height. */
  variant?: "block" | "bar";
}

/** The legend of a colour layer (roadmap 0044): what each style of the chapter means, as its creator wrote it. */
export const ColorLayerLegend = memo(function ColorLayerLegend(props: ColorLayerLegendProps) {
  return props.variant === "bar" ? <BarLegend {...props} /> : <LegendContent {...props} />;
});

/** As the bar variant of `SpeakerLegend`. */
function BarLegend(props: ColorLayerLegendProps) {
  const { name, status } = props;
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const root = useRef<HTMLDivElement>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const panelId = useId();

  useEffect(() => {
    if (!open) return;
    const onPointer = (event: PointerEvent) => {
      if (!root.current?.contains(event.target as Node)) setOpen(false);
    };
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== "Escape") return;
      // the reader leaves a handled Escape alone
      event.preventDefault();
      setOpen(false);
      trigger.current?.focus();
    };
    document.addEventListener("pointerdown", onPointer);
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("pointerdown", onPointer);
      document.removeEventListener("keydown", onKey);
    };
  }, [open]);

  return (
    <div ref={root} className="speaker-bar">
      <Button
        ref={trigger}
        variant="ghost"
        size="sm"
        className="max-w-full"
        aria-label={status === "error" ? t("bible.colorTags.error") : t("bible.colorTags.legend")}
        aria-busy={status === "loading" || undefined}
        aria-expanded={open}
        aria-controls={open ? panelId : undefined}
        onClick={() => setOpen((value) => !value)}
      >
        {status === "error" && <Icon name="warning" />}
        <span className="truncate md:hidden">{t("bible.colorTags.menu")}</span>
        <span className="truncate max-md:hidden">{name ?? t("bible.colorTags.menu")}</span>
      </Button>
      {open && (
        <div id={panelId} className="speaker-popover">
          <LegendContent {...props} />
        </div>
      )}
    </div>
  );
}

function LegendContent({ name, styles, status, onRetry, fewLxxLinks }: ColorLayerLegendProps) {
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
      {status === "ready" && fewLxxLinks && (
        <p className="mt-1 text-fg-muted">{t("bible.colorTags.fewLxxLinks")}</p>
      )}
    </section>
  );
}
