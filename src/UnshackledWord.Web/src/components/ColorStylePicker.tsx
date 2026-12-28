import { memo } from "react";
import { useTranslation } from "react-i18next";
import type { ColorLayer, ColorStyle } from "@/lib/colorLayers/types";
import { Button } from "./Button";
import { ColorStyleSample } from "./ColorStyleSample";

export type ColorStylePickerProps = { busy?: boolean } & (
  | {
      /** The styles of the layer in use, in the order to offer them. */
      styles: readonly ColorStyle[];
      onStyle: (styleId: number) => void;
      onNewStyle?: () => void;
    }
  | {
      /** No own layer is in use: the own ones to choose from. */
      layers: readonly ColorLayer[];
      onLayer: (layerId: number) => void;
      onNewLayer: () => void;
    }
);

/**
 * The choice when tagging (roadmap 0044.6f): styles as samples, one click takes it; without an own layer the own layers.
 * Only phrasing content, so it may stand inside a verse; rows are touch sized below 80rem.
 */
export const ColorStylePicker = memo(function ColorStylePicker(props: ColorStylePickerProps) {
  const { t } = useTranslation();
  const row = (key: number | string, onClick: () => void, children: React.ReactNode) => (
    <Button
      key={key}
      variant="ghost"
      size="sm"
      className="w-full justify-start text-start max-xl:min-h-11"
      disabled={props.busy}
      onClick={onClick}
    >
      {children}
    </Button>
  );
  if ("layers" in props) {
    return (
      <span className="flex flex-col gap-1">
        <span className="px-2 text-xs text-fg-muted">{t("bible.colorTags.chooseLayer")}</span>
        {props.layers.map((layer) => row(layer.id, () => props.onLayer(layer.id), layer.name))}
        {row("new", props.onNewLayer, t("bible.colorTags.newLayer"))}
      </span>
    );
  }
  return (
    <span className="flex flex-col gap-1">
      {props.styles.map((style) =>
        row(
          style.id,
          () => props.onStyle(style.id),
          <ColorStyleSample marks={style} text={style.name} />,
        ),
      )}
      {props.onNewStyle && row("new", props.onNewStyle, t("bible.colorTags.newStyle"))}
    </span>
  );
});
