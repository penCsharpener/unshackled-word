import { useMemo } from "react";
import {
  type CrossReferenceLinkMode,
  CrossReferenceList,
  type CrossReferenceListProps,
} from "@/components/CrossReferenceList";
import type { CrossReference } from "@/lib/bible/types";

const NO_KEYS: ReadonlySet<string> = new Set();

/** Link mode of the page: one object for all verses, the callbacks get the verse. */
export interface VerseLinkMode {
  dragging: boolean;
  onSelectedChange: (verse: number, keys: string[]) => void;
  onDragStart: (verse: number, references: CrossReference[]) => void;
  onDragEnd: () => void;
}

/** What the reader can do with the cross references of a verse; one stable object for all verses. */
export interface TskTools {
  /** "Nur hervorgehobene": list only highlighted links. */
  onlyHighlighted: boolean;
  /** Curate mode (Admin/Maintainer): hidden links are listed greyed. */
  showHidden: boolean;
  /** A click on a link opens the `CrossReferenceEditor`, "Querverweis hinzufügen" after the list (every logged-in user). */
  editable: boolean;
  /** Logged-in non-maintainers (roadmap 0024.6f): the editor sends suggestions. */
  suggest: boolean;
  /** Link mode (roadmap 0024.5f): links are selected and dragged onto a word of their verse. */
  link?: VerseLinkMode;
  /** A link of the verse is hovered (`undefined` = none); the reader marks its word. */
  onHoverReference: (verse: number, reference: CrossReference | undefined) => void;
}

/** The references of a verse that the switches leave. */
export const shownReferences = (
  references: readonly CrossReference[] | undefined,
  { onlyHighlighted, showHidden }: Pick<TskTools, "onlyHighlighted" | "showHidden">,
): CrossReference[] =>
  (references ?? []).filter((r) =>
    onlyHighlighted ? r.rating === "highlight" : showHidden || r.rating !== "hide",
  );

export interface VerseReferencesProps
  extends Pick<CrossReferenceListProps, "books" | "flashKeys" | "texts"> {
  variant: "inline" | "passages";
  verse: number;
  /** Already filtered by `shownReferences`. */
  references: CrossReference[];
  preview: NonNullable<CrossReferenceListProps["preview"]>;
  tools: TskTools;
  /** Link mode: selected keys of this verse. */
  linkSelected?: ReadonlySet<string>;
}

/** `CrossReferenceList` of one verse with the tools of the reader. */
export function VerseReferences({
  variant,
  verse,
  references,
  preview,
  tools,
  linkSelected,
  ...list
}: VerseReferencesProps) {
  const { link, onHoverReference } = tools;
  const listLink = useMemo<CrossReferenceLinkMode | undefined>(
    () =>
      link && {
        selected: linkSelected ?? NO_KEYS,
        dragging: link.dragging,
        onSelectedChange: (keys) => link.onSelectedChange(verse, keys),
        onDragStart: (dragged) => link.onDragStart(verse, dragged),
        onDragEnd: link.onDragEnd,
      },
    [link, linkSelected, verse],
  );
  return (
    <CrossReferenceList
      {...list}
      variant={variant}
      references={references}
      preview={preview}
      showHidden={tools.showHidden}
      editable={tools.editable}
      suggest={tools.suggest}
      link={listLink}
      onHoverReference={(reference) => onHoverReference(verse, reference)}
    />
  );
}
