import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { type ColorStyleDraft, ColorStyleForm } from "@/components/ColorStyleForm";
import { EmptyState } from "@/components/EmptyState";
import { useToast } from "@/components/Toast";
import { useAuth } from "@/lib/auth/AuthContext";
import { colorLayerApi, colorLayerKeys, styleUsage } from "@/lib/colorLayers/api";
import { colorErrorMessage } from "@/lib/colorLayers/errors";
import { marksOf } from "@/lib/colorLayers/marks";
import { moveStyle } from "@/lib/colorLayers/order";
import { keepColorLayer } from "@/lib/colorLayers/queries";
import type {
  ColorLayer,
  ColorStyle,
  ColorStyleTags,
  ColorStyleUsage,
} from "@/lib/colorLayers/types";
import { useStableCallbacks } from "@/lib/useStableCallbacks";
import { ColorStyleRow } from "./ColorStyleRow";
import { DeleteColorStyleDialog } from "./DeleteColorStyleDialog";

const requestOf = (style: ColorStyle) => ({
  ...marksOf(style),
  name: style.name,
  sortOrder: style.sortOrder,
});

/** The styles of a layer in the order of the legend; its creator adds, changes, moves and deletes them. */
export function ColorStyleList({ layer }: { layer: ColorLayer }) {
  const { t } = useTranslation();
  const client = useQueryClient();
  const toast = useToast();
  const { user } = useAuth();
  const userId = user?.userId ?? null;
  const [editing, setEditing] = useState<number | "new">();
  const [leaving, setLeaving] = useState<{ style: ColorStyle; usage: ColorStyleUsage }>();
  const { styles } = layer;
  const editable = layer.mine;

  const keep = (saved: ColorLayer) => keepColorLayer(client, saved, userId);
  const reload = () => client.invalidateQueries({ queryKey: colorLayerKeys.all });
  const failed = (error: unknown, key: "saveFailed" | "deleteFailed") =>
    toast.show(colorErrorMessage(error, t(`colorLayers.${key}`)), "error");

  const save = useMutation({
    mutationFn: ({ name, marks }: ColorStyleDraft) =>
      typeof editing === "number"
        ? colorLayerApi.updateStyle(layer.id, editing, { ...marks, name })
        : colorLayerApi.createStyle(layer.id, { ...marks, name }),
    onSuccess: (saved) => {
      keep(saved);
      setEditing(undefined);
    },
  });

  const move = useMutation({
    // the server moves nothing by itself: every style that changes its number is saved
    mutationFn: async (changed: ColorStyle[]) => {
      for (const style of changed) {
        await colorLayerApi.updateStyle(layer.id, style.id, requestOf(style));
      }
    },
    onMutate: (changed) => {
      const byId = new Map(changed.map((style) => [style.id, style]));
      client.setQueryData<ColorLayer>(
        colorLayerKeys.detail(layer.id, userId),
        (current) =>
          current && {
            ...current,
            styles: current.styles
              .map((style) => byId.get(style.id) ?? style)
              .sort((a, b) => a.sortOrder - b.sortOrder),
          },
      );
    },
    onError: (error) => failed(error, "saveFailed"),
    onSettled: reload,
  });

  const restore = useMutation({
    mutationFn: (style: ColorStyle) => colorLayerApi.createStyle(layer.id, requestOf(style)),
    onSuccess: keep,
    onError: (error) => failed(error, "saveFailed"),
  });

  const remove = useMutation({
    mutationFn: ({ style, tags }: { style: ColorStyle; tags?: ColorStyleTags }) =>
      colorLayerApi.removeStyle(layer.id, style.id, tags),
    onSuccess: (_, { style, tags }) => {
      setLeaving(undefined);
      void reload();
      toast.show(
        t("colorLayers.style.deleted", { name: style.name }),
        "success",
        tags
          ? undefined
          : { action: { label: t("colorLayers.undo"), onAction: () => restore.mutate(style) } },
      );
    },
    onError: (error, { style, tags }) => {
      // used since the page was loaded
      const usage = styleUsage(error);
      if (usage) setLeaving({ style, usage });
      else if (!tags) failed(error, "deleteFailed");
    },
  });

  const actions = useStableCallbacks({
    onEdit: (id: number) => {
      save.reset();
      setEditing(id);
    },
    onMove: (id: number, by: -1 | 1) => {
      if (move.isPending) return;
      const index = styles.findIndex((style) => style.id === id);
      move.mutate(moveStyle(styles, index, by));
    },
    onDelete: (id: number) => {
      const style = styles.find((other) => other.id === id);
      if (!style || remove.isPending) return;
      remove.reset();
      if (style.spanCount + style.bulkTagCount > 0) setLeaving({ style, usage: style });
      else remove.mutate({ style });
    },
  });

  const form = (style?: ColorStyle) => (
    <ColorStyleForm
      key={style?.id ?? "new"}
      colorStyle={style}
      styles={styles}
      saving={save.isPending}
      error={save.isError ? colorErrorMessage(save.error, t("colorLayers.saveFailed")) : ""}
      onSave={save.mutate}
      onCancel={() => setEditing(undefined)}
    />
  );

  return (
    <section aria-labelledby="color-styles-title" className="flex flex-col gap-3">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 id="color-styles-title" className="text-xl font-semibold">
            {t("colorLayers.style.title")}
          </h2>
          <p className="text-sm text-fg-muted">{t("colorLayers.style.order")}</p>
        </div>
        {editable && (
          <Button
            variant="primary"
            disabled={editing === "new"}
            onClick={() => {
              save.reset();
              setEditing("new");
            }}
          >
            {t("colorLayers.style.newTitle")}
          </Button>
        )}
      </div>
      {editable && editing === "new" && form()}
      {styles.length === 0 && editing !== "new" && (
        <EmptyState>{t("colorLayers.style.empty")}</EmptyState>
      )}
      {styles.length > 0 && (
        <ul className="grid gap-3" aria-labelledby="color-styles-title">
          {styles.map((style, index) => (
            <li key={style.id} className="min-w-0">
              {editable && editing === style.id ? (
                form(style)
              ) : (
                <ColorStyleRow
                  colorStyle={style}
                  isFirst={index === 0}
                  isLast={index === styles.length - 1}
                  editable={editable}
                  {...actions}
                />
              )}
            </li>
          ))}
        </ul>
      )}
      {leaving && (
        <DeleteColorStyleDialog
          colorStyle={leaving.style}
          usage={leaving.usage}
          others={styles.filter((style) => style.id !== leaving.style.id)}
          deleting={remove.isPending}
          error={
            remove.isError && !styleUsage(remove.error)
              ? colorErrorMessage(remove.error, t("colorLayers.deleteFailed"))
              : ""
          }
          onDelete={(tags) => remove.mutate({ style: leaving.style, tags })}
          onClose={() => setLeaving(undefined)}
        />
      )}
    </section>
  );
}
