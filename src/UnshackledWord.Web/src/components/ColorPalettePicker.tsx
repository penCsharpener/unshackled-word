import { type KeyboardEvent, memo, useRef } from "react";
import { useTranslation } from "react-i18next";
import { TAG_COLORS, type TagColor } from "@/lib/bible/colorShapes";
import { Button } from "./Button";

const SWATCH: Record<"fill" | "line", Record<TagColor, string>> = {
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

/** The ten colours of a mark (roadmap 0044) as a radio group: swatches with names, arrow keys choose. */
export const ColorPalettePicker = memo(function ColorPalettePicker({
  label,
  tone,
  value,
  onChange,
}: ColorPalettePickerProps) {
  const { t } = useTranslation();
  const group = useRef<HTMLDivElement>(null);

  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    const step =
      event.key === "ArrowRight" || event.key === "ArrowDown"
        ? 1
        : event.key === "ArrowLeft" || event.key === "ArrowUp"
          ? -1
          : 0;
    if (step === 0) return;
    event.preventDefault();
    const next = (TAG_COLORS.indexOf(value) + step + TAG_COLORS.length) % TAG_COLORS.length;
    onChange(TAG_COLORS[next] as TagColor);
    group.current?.querySelectorAll<HTMLElement>('[role="radio"]')[next]?.focus();
  }

  return (
    <div
      ref={group}
      role="radiogroup"
      aria-label={label}
      onKeyDown={onKeyDown}
      className="grid grid-cols-5 gap-1 md:flex md:flex-wrap"
    >
      {TAG_COLORS.map((color) => (
        <Button
          key={color}
          variant="inline"
          role="radio"
          aria-checked={color === value}
          tabIndex={color === value ? 0 : -1}
          onClick={() => onChange(color)}
          className="flex min-h-11 flex-col items-stretch gap-0.5 border-2 border-transparent py-1 text-center text-xs hover:bg-surface-muted aria-checked:border-accent aria-checked:font-semibold md:w-16"
        >
          <span aria-hidden="true" className={`mx-1 h-5 rounded-sm ${SWATCH[tone][color]}`} />
          {t(`colorLayers.colors.${color}`)}
        </Button>
      ))}
    </div>
  );
});
