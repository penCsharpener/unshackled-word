import type { ColorTagLine } from "@/components/ColorTagLines";
import type { ColorStyle, ColorTag } from "./types";

/** The tags on the shown word at `position` of `verse`, for its detail. */
export function wordTagLines(
  tags: readonly ColorTag[],
  styles: readonly ColorStyle[],
  verse: number,
  position: number,
): ColorTagLine[] {
  return tags.flatMap((tag, index) => {
    const style = styles.find((s) => s.id === tag.styleId);
    const here = tag.german.some(
      (r) => r.verse === verse && r.from <= position && position <= r.to,
    );
    return style && here
      ? [{ key: `${tag.id}:${index}`, style, tagId: tag.id, byRule: tag.id.startsWith("b") }]
      : [];
  });
}
