import { useMutation, useQueryClient } from "@tanstack/react-query";
import { type FormEvent, useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { Switch } from "@/components/Switch";
import { TextField } from "@/components/TextField";
import { useToast } from "@/components/Toast";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { colorLayerApi } from "@/lib/colorLayers/api";
import { keepColorLayer } from "@/lib/colorLayers/queries";
import type { ColorLayer } from "@/lib/colorLayers/types";

/** The maintainer's controls of a layer (roadmap 0044.11f): pick it for the seed, hide it with a reason or show it again. */
export function ColorLayerMaintenance({ layer }: { layer: ColorLayer }) {
  const { t } = useTranslation();
  const client = useQueryClient();
  const toast = useToast();
  const userId = useAuth().user?.userId ?? null;
  const formId = useId();
  const [hiding, setHiding] = useState(false);
  const [reason, setReason] = useState("");

  const inSeed = useMutation({
    mutationFn: (value: boolean) => colorLayerApi.setInSeed(layer.id, value),
    onSuccess: (saved) => keepColorLayer(client, saved, userId),
    onError: (error) =>
      toast.show(describeApiError(error, t("colorLayers.maintenance.failed")), "error"),
  });
  const hidden = useMutation({
    mutationFn: (value: { hidden: boolean; reason?: string }) =>
      colorLayerApi.setHidden(layer.id, value.hidden, value.reason),
    onSuccess: (saved) => {
      keepColorLayer(client, saved, userId);
      setHiding(false);
    },
    // while the dialog is open the message stands there
    onError: (error, value) => {
      if (!value.hidden)
        toast.show(describeApiError(error, t("colorLayers.maintenance.failed")), "error");
    },
  });
  const close = () => {
    setHiding(false);
    hidden.reset();
  };
  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (reason.trim()) hidden.mutate({ hidden: true, reason: reason.trim() });
  };

  return (
    <div className="flex flex-wrap items-center gap-3 text-sm">
      <Switch
        checked={layer.inSeed === true}
        disabled={inSeed.isPending}
        onCheckedChange={(value) => inSeed.mutate(value)}
      >
        {t("colorLayers.maintenance.inSeed")}
      </Switch>
      <Button
        size="sm"
        disabled={hidden.isPending}
        onClick={() => {
          if (layer.hidden) return hidden.mutate({ hidden: false });
          setReason("");
          hidden.reset();
          setHiding(true);
        }}
      >
        {t(layer.hidden ? "colorLayers.maintenance.show" : "colorLayers.maintenance.hide")}
      </Button>
      <Dialog
        open={hiding}
        onClose={close}
        dismissible={!hidden.isPending}
        title={t("colorLayers.maintenance.hideTitle")}
        footer={
          <>
            <Button
              variant="primary"
              type="submit"
              form={formId}
              disabled={hidden.isPending || !reason.trim()}
            >
              {t("colorLayers.maintenance.hide")}
            </Button>
            <Button disabled={hidden.isPending} onClick={close}>
              {t("colorLayers.cancel")}
            </Button>
          </>
        }
      >
        <form id={formId} onSubmit={submit} className="flex flex-col gap-3">
          <p className="break-words">
            {t("colorLayers.maintenance.hideText", { name: layer.name })}
          </p>
          <TextField
            label={t("colorLayers.maintenance.reason")}
            value={reason}
            onChange={setReason}
            multiline
            rows={3}
            maxLength={300}
          />
          <FormError
            message={
              hidden.isError
                ? describeApiError(hidden.error, t("colorLayers.maintenance.failed"))
                : ""
            }
          />
        </form>
      </Dialog>
    </div>
  );
}
