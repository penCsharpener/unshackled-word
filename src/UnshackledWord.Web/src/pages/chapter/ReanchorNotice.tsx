import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { describeApiError } from "@/lib/api";
import { noteVerse } from "@/lib/notes/api";
import type { useReaderNotes } from "./useReaderNotes";

/** While an own drifted note is being re-anchored: what to do, and a cancel. */
export function ReanchorNotice({
  notes,
  chapterLabel,
}: {
  notes: ReturnType<typeof useReaderNotes>;
  chapterLabel: string;
}) {
  const { t } = useTranslation();
  const { reanchor, updateNote, setReanchor } = notes;
  if (!reanchor) return null;
  return (
    <div
      role="status"
      className="mt-4 flex flex-wrap items-center gap-2 rounded-md border border-accent bg-surface p-2 font-sans text-sm"
    >
      <span>
        {t("notes.reanchorPrompt", { anchor: `${chapterLabel},${noteVerse(reanchor) ?? ""}` })}
      </span>
      {updateNote.isError && (
        <span role="alert">{describeApiError(updateNote.error, t("notes.reanchorError"))}</span>
      )}
      <Button variant="ghost" size="sm" onClick={() => setReanchor(undefined)}>
        {t("notes.cancel")}
      </Button>
    </div>
  );
}
