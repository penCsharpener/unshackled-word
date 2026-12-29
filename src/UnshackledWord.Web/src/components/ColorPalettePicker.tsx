import { type KeyboardEvent, memo, useRef } from "react";
import { useTranslation } from "react-i18next";
import {
  isCustomColor,
  type PaletteColor,
  TAG_COLORS,
  type TagColor,
} from "@/lib/bible/colorShapes";
import { tagPaint } from "@/lib/colorLayers/paint";
import { Button } from "./Button";

const SWATCH: Record<"fill" | "line", Record<PaletteColor, string>> = {
  fill: {
    yellow: "bg-tag-yellow-fill",
    orange: "bg-tag-orange-fill",
    red: "bg-tag-red-fill",
    pink: "bg-tag-pink-fill",
    purple: "bg-tag-purple-fill",
    blue: "bg-tag-blue-fill",
    teal: "bg-tag-teal-fill",
    green: "bg-tag-green-fill",
    brown: "bg-tag-brown-fill",
    grey: "bg-tag-grey-fill",
  },
  line: {
    yellow: "bg-tag-yellow-line",
    orange: "bg-tag-orange-line",
    red: "bg-tag-red-line",
    pink: "bg-tag-pink-line",
    purple: "bg-tag-purple-line",
    blue: "bg-tag-blue-line",
    teal: "bg-tag-teal-line",
    green: "bg-tag-green-line",
    brown: "bg-tag-brown-line",
    grey: "bg-tag-grey-line",
  },
};

export interface ColorPalettePickerProps {
  /** Accessible name, e.g. the mark that gets the colour. */
  label: string;
  /** Which tone the swatches show: `fill` for areas, `line` for everything drawn. */
  tone: "fill" | "line";
  value: TagColor;
  onChange: (color: TagColor) => void;
}

/** Where the colour field starts before the user chose a colour of their own. */
const FIRST_CUSTOM = "#3366cc";

/**
 * The colours of a mark (roadmap 0044) as a radio group: the ten of the palette and an own one, swatches with names,
 * arrow keys choose. With the own one chosen, a colour field sets it.
 */
export const ColorPalettePicker = memo(function ColorPalettePicker({
  label,
  tone,
  value,
  onChange,
}: ColorPalettePickerProps) {
  const { t } = useTranslation();
  const group = useRef<HTMLDivElement>(null);
  const custom = isCustomColor(value);
  const lastCustom = useRef<TagColor>(FIRST_CUSTOM);
  if (custom) lastCustom.current = value;

  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    const step =
      event.key === "ArrowRight" || event.key === "ArrowDown"
        ? 1
        : event.key === "ArrowLeft" || event.key === "ArrowUp"
          ? -1
          : 0;
    if (step === 0) return;
    event.preventDefault();
    const colors: TagColor[] = [...TAG_COLORS, lastCustom.current];
    const at = custom ? TAG_COLORS.length : TAG_COLORS.indexOf(value);
    const next = (at + step + colors.length) % colors.length;
    onChange(colors[next] as TagColor);
    group.current?.querySelectorAll<HTMLElement>('[role="radio"]')[next]?.focus();
  }

  const option = (color: TagColor, checked: boolean, name: string) => {
    const { className, ref } = tagPaint(
      color,
      SWATCH[tone],
      tone === "fill" ? "tag-custom-bg-fill" : "tag-custom-bg-line",
    );
    return (
      <Button
        key={name}
        variant="inline"
        role="radio"
        aria-checked={checked}
        tabIndex={checked ? 0 : -1}
        onClick={() => onChange(color)}
        className="flex min-h-11 flex-col items-stretch gap-0.5 border-2 border-transparent py-1 text-center text-xs hover:bg-surface-muted aria-checked:border-accent aria-checked:font-semibold md:w-16"
      >
        <span aria-hidden="true" ref={ref} className={`mx-1 h-5 rounded-sm ${className}`} />
        {name}
      </Button>
    );
  };

  return (
    <div className="flex flex-col gap-2">
      <div
        ref={group}
        role="radiogroup"
        aria-label={label}
        onKeyDown={onKeyDown}
        className="grid grid-cols-5 gap-1 md:flex md:flex-wrap"
      >
        {TAG_COLORS.map((color) =>
          option(color, color === value, t(`colorLayers.colors.${color}`)),
        )}
        {option(lastCustom.current, custom, t("colorLayers.colors.custom"))}
      </div>
      {custom && (
        <label className="flex items-center gap-2 text-sm">
          {t("colorLayers.customColor", { mark: label })}
          <input
            type="color"
            value={value}
            onChange={(event) => onChange(event.target.value as TagColor)}
            className="h-11 w-16 cursor-pointer rounded-md border border-border bg-surface p-1"
          />
        </label>
      )}
    </div>
  );
});
