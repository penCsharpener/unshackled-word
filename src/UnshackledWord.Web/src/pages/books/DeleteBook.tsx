import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { useToast } from "@/components/Toast";
import { ApiError, describeApiError } from "@/lib/api";
import { libraryApi, libraryKeys, libraryProblem } from "@/lib/library/api";
import { dropPicks } from "@/lib/library/refresh";
import type { Book } from "@/lib/library/types";

/** "Löschen" with its question; a book in use stays and the dialog says why. */
export function DeleteBook({ book }: { book: Book }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const toast = useToast();
  const [open, setOpen] = useState(false);
  const remove = useMutation({
    mutationFn: async () => {
      try {
        await libraryApi.deleteBook(book.id);
      } catch (error) {
        // somebody else was faster: the book is gone, which is what was asked for
        if (!(error instanceof ApiError && error.status === 404)) throw error;
      }
    },
    onSuccess: () => {
      toast.show(t("library.deleted", { title: book.title }));
      navigate("/books?tab=library", { replace: true });
      dropPicks(queryClient);
      queryClient.removeQueries({ queryKey: libraryKeys.book(book.id) });
      void queryClient.invalidateQueries({ queryKey: libraryKeys.books });
    },
  });
  const inUse = libraryProblem(remove.error)?.code === "inUse";
  const error = !remove.error
    ? ""
    : inUse
      ? t("library.deleteInUse", { title: book.title })
      : describeApiError(remove.error, t("library.deleteFailed"));

  function close() {
    setOpen(false);
    remove.reset();
  }

  return (
    <>
      <Button className="pointer-coarse:min-h-11" onClick={() => setOpen(true)}>
        {t("library.delete")}
      </Button>
      <Dialog
        touch
        open={open}
        onClose={close}
        dismissible={!remove.isPending}
        title={t("library.deleteTitle")}
        footer={
          <>
            <Button className="pointer-coarse:min-h-11" disabled={remove.isPending} onClick={close}>
              {t("library.cancel")}
            </Button>
            {!inUse && (
              <Button
                className="pointer-coarse:min-h-11"
                variant="primary"
                disabled={remove.isPending}
                onClick={() => remove.mutate()}
              >
                {t("library.delete")}
              </Button>
            )}
          </>
        }
      >
        <div className="flex flex-col gap-3">
          <p>{t("library.deleteQuestion", { title: book.title })}</p>
          <FormError message={error} />
        </div>
      </Dialog>
    </>
  );
}
