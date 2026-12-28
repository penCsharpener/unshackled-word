import { useMutation, useQueryClient } from "@tanstack/react-query";
import { type FormEvent, useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { TextField } from "@/components/TextField";
import { useAuth } from "@/lib/auth/AuthContext";
import { colorLayerApi } from "@/lib/colorLayers/api";
import { colorErrorMessage } from "@/lib/colorLayers/errors";
import { keepColorLayer } from "@/lib/colorLayers/queries";
import type { ColorLayer } from "@/lib/colorLayers/types";

export interface ColorLayerDialogProps {
  /** The layer to rename; without it a new one is created, which needs the CC0 confirmation. */
  layer?: ColorLayer;
  onClose: () => void;
  onSaved: (layer: ColorLayer) => void;
}

/** Name and description of a layer. Mount it only while it is open, so it starts with the stored values. */
export function ColorLayerDialog({ layer, onClose, onSaved }: ColorLayerDialogProps) {
  const { t } = useTranslation();
  const formId = useId();
  const client = useQueryClient();
  const { user } = useAuth();
  const [name, setName] = useState(layer?.name ?? "");
  const [description, setDescription] = useState(layer?.description ?? "");
  const [cc0, setCc0] = useState(false);
  const [problem, setProblem] = useState("");
  const save = useMutation({
    mutationFn: () => {
      const body = { name: name.trim(), description: description.trim() || undefined };
      return layer ? colorLayerApi.update(layer.id, body) : colorLayerApi.create({ ...body, cc0 });
    },
    onSuccess: (saved) => {
      keepColorLayer(client, saved, user?.userId ?? null);
      onSaved(saved);
    },
  });

  function submit(event: FormEvent) {
    event.preventDefault();
    const missing = !name.trim() ? "nameMissing" : !layer && !cc0 ? "cc0Missing" : undefined;
    setProblem(missing ? t(`colorLayers.layer.${missing}`) : "");
    if (!missing) save.mutate();
  }

  return (
    <Dialog
      open
      onClose={onClose}
      dismissible={!save.isPending}
      title={t(layer ? "colorLayers.layer.editTitle" : "colorLayers.layer.newTitle")}
      footer={
        <>
          <Button type="submit" form={formId} variant="primary" disabled={save.isPending}>
            {t(layer ? "colorLayers.save" : "colorLayers.layer.create")}
          </Button>
          <Button disabled={save.isPending} onClick={onClose}>
            {t("colorLayers.cancel")}
          </Button>
        </>
      }
    >
      <form id={formId} noValidate onSubmit={submit} className="flex flex-col gap-4">
        <TextField
          label={t("colorLayers.layer.name")}
          value={name}
          onChange={setName}
          maxLength={80}
          autoComplete="off"
        />
        <TextField
          multiline
          rows={3}
          required={false}
          label={t("colorLayers.layer.description")}
          value={description}
          onChange={setDescription}
          maxLength={500}
        />
        {!layer && (
          <label className="flex items-start gap-2">
            <input
              type="checkbox"
              className="mt-1.5"
              checked={cc0}
              onChange={(event) => setCc0(event.target.checked)}
            />
            {t("colorLayers.layer.cc0")}
          </label>
        )}
        <FormError
          message={
            problem ||
            (save.isError ? colorErrorMessage(save.error, t("colorLayers.saveFailed")) : "")
          }
        />
      </form>
    </Dialog>
  );
}
