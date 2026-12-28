import { useMemo, useState } from "react";
import { ColorAllOccurrences } from "@/components/ColorAllOccurrences";
import { ColorRuleDialog } from "@/components/ColorRuleDialog";
import { type ColorTagLine, ColorTagLines } from "@/components/ColorTagLines";
import type { ColorLayer, ColorTag } from "@/lib/colorLayers/types";
import { type TaggedChapter, useColorTagWrites } from "@/lib/colorLayers/writes";

export interface WordColorTagsProps {
  lines: readonly ColorTagLine[];
  /** The own layer in use: its tags can be changed. */
  layer?: ColorLayer;
  tags: readonly ColorTag[];
  chapter: TaggedChapter | null;
  level: number;
  verse: number;
  /** Position of the shown word. */
  position?: number;
  /** Strong's number of the word, for "Alle Vorkommen färben". */
  strongs?: string;
}

/**
 * The colour tags of a word in its detail (roadmap 0044.6f): in an own layer "Stil ändern" and "Entfernen", for a rule
 * "Nur hier nicht" and "Regel bearbeiten", and "Alle Vorkommen färben" (0044.8g).
 */
export function WordColorTags({ strongs, ...tags }: WordColorTagsProps) {
  // kept here, so the dialog stays when the word loses its tag
  const [editing, setEditing] = useState<{ layerId: number; ruleId: number }>();
  const { layer, lines } = tags;
  return (
    <>
      {layer && lines.length > 0 ? (
        <OwnTagLines {...tags} layer={layer} onEdit={setEditing} />
      ) : (
        <ColorTagLines lines={lines} />
      )}
      {strongs && <ColorAllOccurrences strongs={strongs} />}
      {editing && <ColorRuleDialog {...editing} onClose={() => setEditing(undefined)} />}
    </>
  );
}

/** The lines of an own layer, which can be changed. */
function OwnTagLines({
  lines,
  layer,
  tags,
  chapter,
  level,
  verse,
  position,
  onEdit,
}: Omit<WordColorTagsProps, "strongs"> & {
  layer: ColorLayer;
  onEdit: (rule: { layerId: number; ruleId: number }) => void;
}) {
  const writes = useColorTagWrites(chapter, level);
  const changes = useMemo(
    () => ({
      styles: layer.styles,
      onStyle: (tagId: string, styleId: number) =>
        void writes.restyle(layer.id, Number(tagId.slice(1)), styleId),
      onRemove: (tagId: string) => {
        const tag = tags.find((other) => other.id === tagId);
        if (tag) void writes.remove(layer.id, Number(tagId.slice(1)), tag);
      },
      onExcept: (tagId: string) => {
        if (position !== undefined) {
          void writes.except(layer.id, Number(tagId.slice(1)), verse, position);
        }
      },
      onEditRule: (tagId: string) => onEdit({ layerId: layer.id, ruleId: Number(tagId.slice(1)) }),
    }),
    [layer, tags, writes, verse, position, onEdit],
  );
  return <ColorTagLines lines={lines} changes={changes} />;
}
