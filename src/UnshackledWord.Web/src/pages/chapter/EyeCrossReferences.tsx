import { useTranslation } from "react-i18next";
import { CrossReferenceList } from "@/components/CrossReferenceList";
import type { BibleStructureBook, CrossReference } from "@/lib/bible/types";

/** Full TSK list of a verse under its original text in the eye panel (where the side panel does not show it). */
export function EyeCrossReferences({
  references,
  loading,
  books,
  preview,
}: {
  references?: CrossReference[];
  loading: boolean;
  books?: BibleStructureBook[];
  preview: { bookId: number; chapter: number; verse: number; level: number };
}) {
  const { t } = useTranslation();
  if (loading || !references || references.length === 0) return null;
  return (
    <section aria-label={t("bible.sidePanel.eyeSection")} className="map-panel mt-2 font-sans">
      <h3 className="mb-2 text-sm font-medium text-fg-muted">{t("bible.sidePanel.eyeSection")}</h3>
      <CrossReferenceList
        variant="inline"
        references={references}
        books={books}
        preview={preview}
      />
    </section>
  );
}
