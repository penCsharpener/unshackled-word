import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useParams } from "react-router";
import { Button } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { Tabs } from "@/components/Tabs";
import { ApiError, describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import { useColorLayer } from "@/lib/colorLayers/queries";
import { ActivateColorLayer } from "./colorLayers/ActivateColorLayer";
import { ColorLayerDialog } from "./colorLayers/ColorLayerDialog";
import { ColorLayerMaintenance } from "./colorLayers/ColorLayerMaintenance";
import { ColorRuleList } from "./colorLayers/ColorRuleList";
import { ColorSpanList } from "./colorLayers/ColorSpanList";
import { ColorStyleList } from "./colorLayers/ColorStyleList";
import { DeleteColorLayer } from "./colorLayers/DeleteColorLayer";
import { LayerFacts } from "./colorLayers/LayerFacts";

/** One colour layer (`/color-layers/:id`, roadmap 0044): its creator edits, everybody else sees it without controls. */
export function ColorLayerPage() {
  const { t } = useTranslation();
  const maintainer = hasWriteRole(useAuth().user);
  const { id: param } = useParams();
  const id = param && /^\d{1,9}$/.test(param) ? Number(param) : undefined;
  const query = useColorLayer(id);
  const [renaming, setRenaming] = useState(false);
  const [tab, setTab] = useState("styles");
  const layer = query.data;
  const missing =
    id === undefined || (query.error instanceof ApiError && query.error.status === 404);

  return (
    <section className="mx-auto flex w-full max-w-5xl flex-col gap-4 md:p-4">
      <Link to="/color-layers" className="self-start text-sm text-accent hover:underline">
        ‹ {t("colorLayers.back")}
      </Link>
      {missing ? (
        <EmptyState>{t("colorLayers.notFound")}</EmptyState>
      ) : (
        <>
          <FormError
            message={
              query.isError ? describeApiError(query.error, t("colorLayers.loadFailed")) : ""
            }
          />
          {query.isPending && <p className="text-sm text-fg-muted">{t("colorLayers.loading")}</p>}
        </>
      )}
      {layer && !missing && (
        <>
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div className="min-w-0 flex-1 basis-60">
              <h1 className="break-words text-2xl font-semibold">{layer.name}</h1>
              {layer.description && <p className="break-words">{layer.description}</p>}
              <LayerFacts layer={layer} />
            </div>
            <div className="flex flex-wrap items-center gap-2">
              <ActivateColorLayer layerId={layer.id} name={layer.name} />
              {layer.mine && (
                <>
                  <Button size="sm" onClick={() => setRenaming(true)}>
                    {t("colorLayers.layer.rename")}
                  </Button>
                  <DeleteColorLayer layer={layer} />
                </>
              )}
            </div>
          </div>
          {maintainer && <ColorLayerMaintenance key={layer.id} layer={layer} />}
          <Tabs
            label={t("colorLayers.tabs.label")}
            tabs={[
              { key: "styles", label: t("colorLayers.tabs.styles") },
              { key: "rules", label: t("colorLayers.tabs.rules") },
              { key: "spans", label: t("colorLayers.tabs.spans") },
            ]}
            active={tab}
            onChange={setTab}
          >
            {tab === "styles" ? (
              <ColorStyleList key={layer.id} layer={layer} />
            ) : tab === "rules" ? (
              <ColorRuleList key={layer.id} layer={layer} />
            ) : (
              <ColorSpanList key={layer.id} layer={layer} />
            )}
          </Tabs>
          {renaming && (
            <ColorLayerDialog
              layer={layer}
              onClose={() => setRenaming(false)}
              onSaved={() => setRenaming(false)}
            />
          )}
        </>
      )}
    </section>
  );
}
