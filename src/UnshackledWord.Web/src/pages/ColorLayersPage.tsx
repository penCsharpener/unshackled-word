import { memo, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate } from "react-router";
import { Button, buttonClasses } from "@/components/Button";
import { ColorStyleSample } from "@/components/ColorStyleSample";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { useColorLayers } from "@/lib/colorLayers/queries";
import type { ColorLayer } from "@/lib/colorLayers/types";
import { ActivateColorLayer } from "./colorLayers/ActivateColorLayer";
import { ColorLayerDialog } from "./colorLayers/ColorLayerDialog";
import { LayerFacts } from "./colorLayers/LayerFacts";

/** All colour layers (`/color-layers`, roadmap 0044), the caller's own first; signed-in users create one. */
export function ColorLayersPage() {
  const { t } = useTranslation();
  const { status } = useAuth();
  const navigate = useNavigate();
  const [creating, setCreating] = useState(false);
  const query = useColorLayers();
  const layers = useMemo(
    () => query.data && [...query.data].sort((a, b) => Number(b.mine) - Number(a.mine)),
    [query.data],
  );
  const canCreate = status === "authenticated";
  const create = (
    <Button variant="primary" onClick={() => setCreating(true)}>
      {t("colorLayers.layer.new")}
    </Button>
  );

  return (
    <section className="mx-auto flex w-full max-w-5xl flex-col gap-4 md:p-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-2xl font-semibold">{t("colorLayers.title")}</h1>
        {canCreate && !!layers?.length && create}
      </div>
      <p className="text-fg-muted">{t("colorLayers.intro")}</p>
      <FormError
        message={query.isError ? describeApiError(query.error, t("colorLayers.loadFailed")) : ""}
      />
      {query.isPending && <p className="text-sm text-fg-muted">{t("colorLayers.loading")}</p>}
      {layers?.length === 0 && (
        <EmptyState>
          <div className="flex flex-col items-start gap-3">
            <p>{t(canCreate ? "colorLayers.empty" : "colorLayers.emptySignedOut")}</p>
            {canCreate && create}
          </div>
        </EmptyState>
      )}
      {!!layers?.length && (
        <ul className="grid gap-3" aria-label={t("colorLayers.title")}>
          {layers.map((layer) => (
            <LayerRow key={layer.id} layer={layer} />
          ))}
        </ul>
      )}
      {creating && (
        <ColorLayerDialog
          onClose={() => setCreating(false)}
          onSaved={(layer) => navigate(`/color-layers/${layer.id}`)}
        />
      )}
    </section>
  );
}

const LayerRow = memo(function LayerRow({ layer }: { layer: ColorLayer }) {
  const { t } = useTranslation();
  const action = t(layer.mine ? "colorLayers.edit" : "colorLayers.view");
  return (
    <li className="flex min-w-0 flex-col gap-3 rounded-lg border border-border bg-surface p-4">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0 flex-1 basis-60">
          <h2 className="break-words text-lg font-semibold">{layer.name}</h2>
          {layer.description && <p className="break-words text-sm">{layer.description}</p>}
          <LayerFacts layer={layer} />
        </div>
        <ActivateColorLayer layerId={layer.id} name={layer.name} />
        <Link
          to={`/color-layers/${layer.id}`}
          aria-label={`${action}: ${layer.name}`}
          className={buttonClasses({ size: "sm" })}
        >
          {action}
        </Link>
      </div>
      {layer.styles.length > 0 && (
        <ul
          className="flex flex-wrap gap-2"
          aria-label={t("colorLayers.stylesOf", { name: layer.name })}
        >
          {layer.styles.map((style) => (
            <li key={style.id} className="max-w-full">
              <ColorStyleSample marks={style} text={style.name} />
            </li>
          ))}
        </ul>
      )}
    </li>
  );
});
