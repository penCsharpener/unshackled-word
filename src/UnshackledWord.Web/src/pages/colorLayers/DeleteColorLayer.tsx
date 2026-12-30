import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { useToast } from "@/components/Toast";
import { describeApiError } from "@/lib/api";
import { colorLayerApi, colorLayerKeys } from "@/lib/colorLayers/api";
import { colorGroupKeys } from "@/lib/colorLayers/groups";
import type { ColorLayer } from "@/lib/colorLayers/types";

/** The delete button of a layer; its confirmation names what is lost with it. */
export function DeleteColorLayer({ layer }: { layer: ColorLayer }) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const client = useQueryClient();
  const navigate = useNavigate();
  const toast = useToast();
  const remove = useMutation({
    mutationFn: () => colorLayerApi.remove(layer.id),
    onSuccess: () => {
      toast.show(t("colorLayers.layer.deleted", { name: layer.name }));
      navigate("/color-layers", { replace: true });
      // not the open layer: asking for it again would only answer 404
      client.removeQueries({ queryKey: colorLayerKeys.all });
      // its rules no longer use any word group
      void client.invalidateQueries({ queryKey: colorGroupKeys.all, refetchType: "none" });
    },
  });
  const close = () => {
    setOpen(false);
    remove.reset();
  };

  return (
    <>
      <Button size="sm" onClick={() => setOpen(true)}>
        {t("colorLayers.layer.delete")}
      </Button>
      <Dialog
        open={open}
        onClose={close}
        dismissible={!remove.isPending}
        title={t("colorLayers.layer.deleteTitle")}
        footer={
          <>
            <Button variant="primary" disabled={remove.isPending} onClick={() => remove.mutate()}>
              {t("colorLayers.delete")}
            </Button>
            <Button disabled={remove.isPending} onClick={close}>
              {t("colorLayers.cancel")}
            </Button>
          </>
        }
      >
        <p className="break-words">
          {t("colorLayers.layer.deleteText", {
            name: layer.name,
            styles: t("colorLayers.styles", { count: layer.styles.length }),
            rules: t("colorLayers.rules", { count: layer.bulkTagCount }),
            spans: t("colorLayers.spans", { count: layer.spanCount }),
          })}
        </p>
        <FormError
          message={
            remove.isError ? describeApiError(remove.error, t("colorLayers.deleteFailed")) : ""
          }
        />
      </Dialog>
    </>
  );
}
