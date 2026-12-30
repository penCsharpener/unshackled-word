import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { ColorRuleForm } from "@/components/ColorRuleForm";
import { EmptyState } from "@/components/EmptyState";
import { useToast } from "@/components/Toast";
import { useAuth } from "@/lib/auth/AuthContext";
import { colorLayerApi, colorLayerKeys } from "@/lib/colorLayers/api";
import { colorErrorMessage } from "@/lib/colorLayers/errors";
import { moveStyle } from "@/lib/colorLayers/order";
import { keepColorLayer } from "@/lib/colorLayers/queries";
import type {
  ColorLayer,
  ColorOccurrence,
  ColorRule,
  SaveColorRuleRequest,
} from "@/lib/colorLayers/types";
import { useStableCallbacks } from "@/lib/useStableCallbacks";
import { ColorRuleRow } from "./ColorRuleRow";

const requestOf = (rule: ColorRule): SaveColorRuleRequest => ({
  styleId: rule.styleId,
  sortOrder: rule.sortOrder,
  wordClasses: rule.wordClasses,
  keys: rule.keys,
  excludedKeys: rule.excludedKeys,
  groupIds: rule.groupIds,
});

/** All occurrences a rule leaves out, page by page: deleting removes them, "undo" brings them back. */
async function exceptionsOf(layerId: number, rule: ColorRule): Promise<ColorOccurrence[]> {
  const found: ColorOccurrence[] = [];
  if (rule.exceptionCount === 0) return found;
  for (let page = 1; ; page++) {
    const answer = await colorLayerApi.previewRule({
      wordClasses: rule.wordClasses,
      keys: rule.keys,
      excludedKeys: rule.excludedKeys,
      groupIds: rule.groupIds,
      layerId,
      bulkTagId: rule.id,
      onlyExceptions: true,
      page,
    });
    found.push(
      ...answer.occurrences.map(({ lxxRefId, position, occurrence }) => ({
        lxxRefId,
        position,
        occurrence,
      })),
    );
    if (answer.occurrences.length === 0 || page * answer.pageSize >= answer.total) return found;
  }
}

/** The tab "Regeln" of a layer: its rules in their order; the creator adds, changes, moves and deletes them. */
export function ColorRuleList({ layer }: { layer: ColorLayer }) {
  const { t } = useTranslation();
  const client = useQueryClient();
  const toast = useToast();
  const userId = useAuth().user?.userId ?? null;
  const [editing, setEditing] = useState<number | "new">();
  const rules = layer.bulkTags ?? [];
  const editable = layer.mine;

  const keep = (saved: ColorLayer) => keepColorLayer(client, saved, userId);
  const failed = (error: unknown, key: "saveFailed" | "deleteFailed") =>
    toast.show(colorErrorMessage(error, t(`colorLayers.${key}`)), "error");

  const move = useMutation({
    // the server moves nothing by itself: every rule that changes its number is saved
    mutationFn: async (changed: ColorRule[]) => {
      for (const rule of changed) {
        await colorLayerApi.updateRule(layer.id, rule.id, requestOf(rule));
      }
    },
    onMutate: (changed) => {
      const byId = new Map(changed.map((rule) => [rule.id, rule]));
      client.setQueryData<ColorLayer>(
        colorLayerKeys.detail(layer.id, userId),
        (current) =>
          current && {
            ...current,
            bulkTags: current.bulkTags
              ?.map((rule) => byId.get(rule.id) ?? rule)
              .sort((a, b) => a.sortOrder - b.sortOrder),
          },
      );
    },
    onError: (error) => failed(error, "saveFailed"),
    onSettled: () => client.invalidateQueries({ queryKey: colorLayerKeys.all }),
  });

  const restore = useMutation({
    mutationFn: (body: SaveColorRuleRequest) => colorLayerApi.createRule(layer.id, body),
    onSuccess: keep,
    onError: (error) => failed(error, "saveFailed"),
  });

  const remove = useMutation({
    mutationFn: async (rule: ColorRule) => {
      const exceptions = await exceptionsOf(layer.id, rule);
      return { exceptions, saved: await colorLayerApi.removeRule(layer.id, rule.id) };
    },
    onSuccess: ({ exceptions, saved }, rule) => {
      keep(saved);
      toast.show(t("colorLayers.rule.deleted"), "success", {
        action: {
          label: t("colorLayers.undo"),
          onAction: () => restore.mutate({ ...requestOf(rule), exceptions }),
        },
      });
    },
    onError: (error) => failed(error, "deleteFailed"),
  });

  const actions = useStableCallbacks({
    onEdit: (id: number) => setEditing(id),
    onMove: (id: number, by: -1 | 1) => {
      if (move.isPending) return;
      const index = rules.findIndex((rule) => rule.id === id);
      move.mutate(moveStyle(rules, index, by));
    },
    onDelete: (id: number) => {
      const rule = rules.find((other) => other.id === id);
      if (rule && !remove.isPending) remove.mutate(rule);
    },
  });

  const form = (rule?: ColorRule) => (
    <ColorRuleForm
      key={rule?.id ?? "new"}
      layer={layer}
      rule={rule}
      onSaved={() => setEditing(undefined)}
      onCancel={() => setEditing(undefined)}
    />
  );

  return (
    <section aria-labelledby="color-rules-title" className="flex flex-col gap-3">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 id="color-rules-title" className="text-xl font-semibold">
            {t("colorLayers.rule.title")}
          </h2>
          <p className="text-sm text-fg-muted">{t("colorLayers.rule.order")}</p>
        </div>
        {editable && (
          <Button variant="primary" disabled={editing === "new"} onClick={() => setEditing("new")}>
            {t("colorLayers.rule.newTitle")}
          </Button>
        )}
      </div>
      {editable && editing === "new" && form()}
      {rules.length === 0 && editing !== "new" && (
        <EmptyState>{t("colorLayers.rule.empty")}</EmptyState>
      )}
      {rules.length > 0 && (
        <ul className="grid gap-3" aria-labelledby="color-rules-title">
          {rules.map((rule, index) => (
            <li key={rule.id} className="min-w-0">
              {editable && editing === rule.id ? (
                form(rule)
              ) : (
                <ColorRuleRow
                  rule={rule}
                  colorStyle={layer.styles.find((style) => style.id === rule.styleId)}
                  isFirst={index === 0}
                  isLast={index === rules.length - 1}
                  editable={editable}
                  {...actions}
                />
              )}
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
