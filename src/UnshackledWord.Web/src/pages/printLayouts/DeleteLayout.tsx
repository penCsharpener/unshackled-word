import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { useToast } from "@/components/Toast";
import { printLayoutApi, printLayoutKeys, printLayoutProblem } from "@/lib/printLayouts/api";
import type { PrintLayout } from "@/lib/printLayouts/types";
import { saveErrorMessage } from "./messages";

/** The delete button with its confirmation. */
export function DeleteLayout({ layout }: { layout: PrintLayout }) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const toast = useToast();
  const remove = useMutation({
    mutationFn: () => printLayoutApi.remove(layout.id),
    onSuccess: () => {
      toast.show(t("printLayouts.deleted", { name: layout.name }));
      navigate("/print-layouts", { replace: true });
      // not the open detail: asking for it again would only answer 404
      queryClient.removeQueries({ queryKey: printLayoutKeys.all });
    },
  });
  const close = () => {
    setOpen(false);
    remove.reset();
  };

  return (
    <>
      <Button variant="secondary" onClick={() => setOpen(true)}>
        {t("printLayouts.delete")}
      </Button>
      <Dialog
        open={open}
        onClose={close}
        dismissible={!remove.isPending}
        title={t("printLayouts.deleteTitle")}
        footer={
          <>
            <Button variant="primary" disabled={remove.isPending} onClick={() => remove.mutate()}>
              {t("printLayouts.deleteConfirm")}
            </Button>
            <Button variant="secondary" disabled={remove.isPending} onClick={close}>
              {t("printLayouts.cancel")}
            </Button>
          </>
        }
      >
        <p>{t("printLayouts.deleteText", { name: layout.name, pages: layout.recordedPages })}</p>
        <FormError
          message={
            remove.isError
              ? saveErrorMessage(
                  t,
                  remove.error,
                  printLayoutProblem(remove.error),
                  "printLayouts.deleteFailed",
                )
              : ""
          }
        />
      </Dialog>
    </>
  );
}
