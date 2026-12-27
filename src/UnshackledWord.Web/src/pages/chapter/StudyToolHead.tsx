import { DANIEL_BOOK_ID } from "@/lib/bible/lxx";
import type { StudyTool } from "@/lib/bible/readerLayout";
import { StudyToolOptions, type StudyToolOptionsProps } from "./StudyToolOptions";
import type { useChapterSidePanel } from "./useChapterSidePanel";

export interface StudyToolHeadProps {
  tool: StudyTool;
  variant?: StudyToolOptionsProps["variant"];
  /** The settings of the side panels; status and retry may be those of several chapters (book view). */
  side: Omit<ReturnType<typeof useChapterSidePanel>, "retry"> & {
    retry: (tool: StudyTool) => void;
  };
  bookId: number;
  signedIn: boolean;
  canRevise: boolean;
  /** Absent where references cannot be placed on words. */
  linkMode?: { checked: boolean; onChange: (value: boolean) => void };
}

/** Options and status of one tool, fed from the state of the chapter; each side column has its own. */
export function StudyToolHead({
  tool,
  variant,
  side,
  bookId,
  signedIn,
  canRevise,
  linkMode,
}: StudyToolHeadProps) {
  const german = tool === "original" && side.germanOriginal;
  return (
    <StudyToolOptions
      mode={tool}
      variant={variant}
      german={german}
      status={german ? "idle" : side.statusOf(tool)}
      edition={german ? undefined : side.edition}
      onRetry={() => side.retry(tool)}
      lxxForm={
        bookId === DANIEL_BOOK_ID ? { value: side.lxxForm, onChange: side.setLxxForm } : undefined
      }
      tsk={{
        onlyHighlighted: side.onlyHighlighted,
        onOnlyHighlightedChange: side.setOnlyHighlighted,
        edit: signedIn ? { checked: side.tskEditMode, onChange: side.setTskEditMode } : undefined,
        curate: canRevise ? { checked: side.curateTsk, onChange: side.setCurateTsk } : undefined,
        link: signedIn ? linkMode : undefined,
      }}
    />
  );
}
