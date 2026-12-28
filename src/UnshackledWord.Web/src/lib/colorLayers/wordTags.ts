import type { ColorTagLine } from "@/components/ColorTagLines";
import type { ColorStyle, ColorTag } from "./types";

/** The tags on the shown word at `position` of `verse`, for its detail. */
export function wordTagLines(
  tags: readonly ColorTag[],
  styles: readonly ColorStyle[],
  verse: number,
  position: number,
): ColorTagLine[] {
  // a rule can be listed twice (by Strong's number and by word class): one line
  const seen = new Set<string>();
  return tags.flatMap((tag, index) => {
    const style = styles.find((s) => s.id === tag.styleId);
    const here = tag.german.some(
      (r) => r.verse === verse && r.from <= position && position <= r.to,
    );
    if (!style || !here || seen.has(tag.id)) return [];
    seen.add(tag.id);
    return [{ key: `${tag.id}:${index}`, style, tagId: tag.id, byRule: tag.id.startsWith("b") }];
  });
}
