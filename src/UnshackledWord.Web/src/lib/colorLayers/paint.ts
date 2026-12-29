import { isCustomColor, type PaletteColor, type TagColor } from "@/lib/bible/colorShapes";

/**
 * Class of a mark's colour. A user's own colour goes into a CSS variable, from which `tag-custom-*` derives the readable
 * tone (styles/index.css); a ref sets it, the app has no inline styles.
 */
export function tagPaint(
  color: TagColor,
  palette: Record<PaletteColor, string>,
  custom: "tag-custom-fill" | "tag-custom-stroke" | "tag-custom-bg-fill" | "tag-custom-bg-line",
): { className: string; ref?: (element: HTMLElement | SVGElement | null) => void } {
  return isCustomColor(color)
    ? {
        className: custom,
        ref: (element) => element?.style.setProperty("--uw-tag-custom", color),
      }
    : { className: palette[color] };
}
