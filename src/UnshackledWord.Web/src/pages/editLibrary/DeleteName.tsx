import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { useToast } from "@/components/Toast";
import { ApiError, describeApiError } from "@/lib/api";
import { libraryApi, libraryProblem } from "@/lib/library/api";
import { refreshLibrary } from "@/lib/library/refresh";
import type { NameKind } from "@/lib/library/types";

interface DeleteNameProps {
  kind: NameKind;
  id: number;
  name: string;
  onClose: () => void;
}

/** The question before an unused author or publisher is deleted; one in use stays. Mounted while open. */
export function DeleteName({ kind, id, name, onClose }: DeleteNameProps) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const toast = useToast();
  const remove = useMutation({
    mutationFn: async () => {
      try {
        await libraryApi.deleteName(kind, id);
      } catch (error) {
        // somebody else was faster: the entry is gone, which is what was asked for
        if (!(error instanceof ApiError && error.status === 404)) throw error;
      }
    },
    onSuccess: () => {
      toast.show(t("library.deleted", { title: name }));
      refreshLibrary(queryClient);
      onClose();
    },
    onError: () => refreshLibrary(queryClient),
  });
  const inUse = libraryProblem(remove.error)?.code === "inUse";
  const error = !remove.error
    ? ""
    : inUse
      ? t("library.manage.inUse", { name })
      : describeApiError(remove.error, t("library.manage.deleteFailed"));

  return (
    <Dialog
      open
      onClose={onClose}
      dismissible={!remove.isPending}
      title={t(`library.manage.deleteTitle.${kind}`)}
      footer={
        <>
          <Button disabled={remove.isPending} onClick={onClose}>
            {t("library.cancel")}
          </Button>
          {!inUse && (
            <Button variant="primary" disabled={remove.isPending} onClick={() => remove.mutate()}>
              {t("library.delete")}
            </Button>
          )}
        </>
      }
    >
      <div className="flex flex-col gap-3">
        <p>{t("library.deleteQuestion", { title: name })}</p>
        <FormError message={error} />
      </div>
    </Dialog>
  );
}
