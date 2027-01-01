import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { useToast } from "@/components/Toast";
import { describeApiError } from "@/lib/api";
import { bookNotesApi, refreshBookNotes } from "@/lib/bookNotes/api";
import { saveBlob } from "@/lib/download";
import { libraryProblem } from "@/lib/library/api";

/** "Notizen herunterladen": the own notes on one book as a Markdown file in the language of the page. */
export function NotesDownload({ bookId }: { bookId: number }) {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const toast = useToast();
  const save = useMutation({
    mutationFn: () => bookNotesApi.download(bookId, i18n.language.startsWith("en") ? "en" : "de"),
    onSuccess: ({ blob, fileName }) => saveBlob(blob, fileName),
    onError: (error) => {
      // deleted on another device: the card reloads and this button goes, so the message cannot stay here
      if (libraryProblem(error)?.code === "notFound") {
        toast.show(t("bookNotes.nothingToDownload"));
        refreshBookNotes(queryClient);
      }
    },
  });
  const code = libraryProblem(save.error)?.code;
  return (
    <div className="flex flex-col items-start gap-1 border-t border-border pt-3">
      <Button
        className="pointer-coarse:min-h-11"
        disabled={save.isPending}
        onClick={() => save.mutate()}
      >
        {t("bookNotes.download")}
      </Button>
      <p className="text-xs text-fg-muted">{t("bookNotes.downloadHint")}</p>
      <FormError
        message={
          !save.error || code === "notFound"
            ? ""
            : code === "unknownBook"
              ? t("bookNotes.downloadUnknownBook")
              : describeApiError(save.error, t("bookNotes.downloadFailed"))
        }
      />
    </div>
  );
}
