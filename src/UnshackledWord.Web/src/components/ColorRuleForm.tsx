import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { memo, useCallback, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import { bookName } from "@/lib/bible/books";
import { useBibleStructure } from "@/lib/bible/queries";
import { colorLayerApi, colorLayerKeys } from "@/lib/colorLayers/api";
import { toggleKeys } from "@/lib/colorLayers/chapterKeys";
import { colorErrorMessage } from "@/lib/colorLayers/errors";
import {
  type ColorGroup,
  colorGroupApi,
  colorGroupKeys,
  useColorGroups,
} from "@/lib/colorLayers/groups";
import { keepColorLayer } from "@/lib/colorLayers/queries";
import {
  COLOR_WORD_CLASSES,
  type ColorHit,
  type ColorLayer,
  type ColorMarks,
  type ColorOccurrence,
  type ColorRule,
  type ColorRulePreview,
  type ColorRulePreviewRequest,
  type ColorRuleTargets,
  type ColorWordClass,
} from "@/lib/colorLayers/types";
import { useDebouncedValue } from "@/lib/useDebouncedValue";
import { useStableCallbacks } from "@/lib/useStableCallbacks";
import { Button } from "./Button";
import { ColorRuleChapterBox } from "./ColorRuleChapterBox";
import { ColorRuleHitList, hitKey } from "./ColorRuleHitList";
import { type ColorStyleDraft, ColorStyleForm } from "./ColorStyleForm";
import { ColorStyleSample } from "./ColorStyleSample";
import { FormError } from "./FormError";
import { Pagination } from "./Pagination";
import { Select } from "./Select";
import { StrongsKeyChips } from "./StrongsKeyChips";
import { Switch } from "./Switch";
import { TextField } from "./TextField";
import { useToast } from "./Toast";

const PREVIEW_DEBOUNCE_MS = 400;
/** Strong's numbers of the counts shown before "show all": a word class has thousands. */
const KEY_ROWS = 12;
const NEW_STYLE = "new";
/** How hits show before a style is chosen. */
const NO_STYLE: ColorMarks = {
  dottedUnderline: "grey",
  quotesDouble: false,
  bold: false,
  italic: false,
};

const occurrenceOf = (key: string): ColorOccurrence => {
  const [lxxRefId = 0, position = 0, occurrence = 0] = key.split(":").map(Number);
  return { lxxRefId, position, occurrence };
};

export interface ColorRuleFormProps {
  /** The layer the rule belongs to; the caller created it. */
  layer: ColorLayer;
  /** The rule to change; without it the form makes a new one. */
  rule?: ColorRule;
  /** Strong's numbers a new rule starts with. */
  initialKeys?: readonly string[];
  onSaved: () => void;
  onCancel: () => void;
  /** False where the surrounding dialog already has the title. */
  heading?: boolean;
}

/**
 * A colour rule (roadmap 0044.8f): Strong's numbers and word classes, excluded numbers, a style of the layer (or a new
 * one), and what that hits, before saving. Switching an occurrence off stores an exception at once for a saved rule,
 * and with the rule for a new one. The draft stays in here.
 */
export function ColorRuleForm({
  layer,
  rule,
  initialKeys = [],
  onSaved,
  onCancel,
  heading = true,
}: ColorRuleFormProps) {
  const { t, i18n } = useTranslation();
  const client = useQueryClient();
  const { user } = useAuth();
  const userId = user?.userId ?? null;
  const maintainer = hasWriteRole(user);
  const books = useBibleStructure().data;
  const [targets, setTargets] = useState<ColorRuleTargets>(() => ({
    wordClasses: rule?.wordClasses ?? [],
    keys: rule?.keys ?? [...initialKeys],
    excludedKeys: rule?.excludedKeys ?? [],
    groupIds: rule?.groupIds ?? [],
  }));
  const [styleId, setStyleId] = useState<number | undefined>(rule?.styleId);
  const [newStyle, setNewStyle] = useState(false);
  const [choices, setChoices] = useState<ReadonlyMap<string, boolean>>(() => new Map());
  const [book, setBook] = useState<number>();
  const [onlyExceptions, setOnlyExceptions] = useState(false);
  const [page, setPage] = useState(1);
  const [problem, setProblem] = useState("");
  /** The pair of buttons last used: the message of a failed save shows next to it. */
  const [usedTop, setUsedTop] = useState(false);

  const style = layer.styles.find((other) => other.id === styleId);
  const marks: ColorMarks = style ?? NO_STYLE;
  const hasTargets =
    targets.wordClasses.length > 0 || targets.keys.length > 0 || targets.groupIds.length > 0;

  // a new rule sends its exceptions; a saved one has them on the server
  const ruleId = rule?.id;
  const exceptions = useMemo(
    () =>
      ruleId === undefined
        ? [...choices].flatMap(([key, out]) => (out ? [occurrenceOf(key)] : []))
        : undefined,
    [ruleId, choices],
  );
  const request = useMemo<ColorRulePreviewRequest>(
    () => ({
      ...targets,
      ...(ruleId === undefined ? { exceptions } : { layerId: layer.id, bulkTagId: ruleId }),
      book,
      onlyExceptions,
      page,
    }),
    [targets, ruleId, layer.id, exceptions, book, onlyExceptions, page],
  );
  const settled = useDebouncedValue(request, PREVIEW_DEBOUNCE_MS);
  const settledTargets =
    settled.wordClasses.length > 0 || settled.keys.length > 0 || settled.groupIds.length > 0;
  const preview = useQuery({
    queryKey: colorLayerKeys.preview(userId, settled),
    queryFn: ({ signal }) => colorLayerApi.previewRule(settled, signal),
    enabled: settledTargets,
    placeholderData: keepPreviousData,
  });
  const data = hasTargets ? preview.data : undefined;
  const counting = hasTargets && (settled !== request || preview.isFetching);
  const pageCount = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;
  // the last hit of the last page left the filter
  if (data && !preview.isPlaceholderData && page > pageCount) setPage(pageCount);

  const change = useCallback((next: (current: ColorRuleTargets) => ColorRuleTargets) => {
    setTargets(next);
    setPage(1);
  }, []);
  const toggleWord = useCallback(
    (keys: readonly string[]) =>
      change((current) => ({ ...current, keys: toggleKeys(current.keys, keys) })),
    [change],
  );

  const save = useMutation({
    mutationFn: (chosen: number) => {
      const body = { ...targets, styleId: chosen };
      return rule
        ? colorLayerApi.updateRule(layer.id, rule.id, body)
        : colorLayerApi.createRule(layer.id, { ...body, exceptions });
    },
    onSuccess: (saved) => {
      keepColorLayer(client, saved, userId);
      onSaved();
    },
  });

  const addStyle = useMutation({
    mutationFn: ({ name, marks }: ColorStyleDraft) =>
      colorLayerApi.createStyle(layer.id, { ...marks, name }),
    onSuccess: (saved) => {
      const known = new Set(layer.styles.map((other) => other.id));
      keepColorLayer(client, saved, userId);
      setStyleId(saved.styles.find((other) => !known.has(other.id))?.id);
      setNewStyle(false);
    },
  });

  const { onToggle } = useStableCallbacks({
    onToggle: (hit: ColorHit, excluded: boolean) => {
      const key = hitKey(hit);
      setChoices((current) => new Map(current).set(key, excluded));
      if (!rule) return;
      const at = occurrenceOf(key);
      const write = excluded ? colorLayerApi.addException : colorLayerApi.removeException;
      write(layer.id, rule.id, at).then(
        (saved) => {
          keepColorLayer(client, saved, userId);
          void client.invalidateQueries({ queryKey: colorLayerKeys.previews });
        },
        (error: unknown) => {
          setChoices((current) => new Map(current).set(key, !excluded));
          setProblem(colorErrorMessage(error, t("colorLayers.saveFailed")));
        },
      );
    },
  });

  const submit = (top: boolean) => {
    setUsedTop(top);
    const missing = !hasTargets ? "targetsMissing" : !style ? "styleMissing" : undefined;
    setProblem(missing ? t(`colorLayers.rule.${missing}`) : "");
    if (!missing && style) save.mutate(style.id);
  };

  // above and below the hits, which can be long
  const actions = (top: boolean) => (
    <>
      <FormError
        message={
          top === (usedTop && hasTargets)
            ? problem ||
              (save.isError ? colorErrorMessage(save.error, t("colorLayers.saveFailed")) : "")
            : ""
        }
      />
      <div className="flex flex-wrap gap-2">
        <Button variant="primary" disabled={save.isPending} onClick={() => submit(top)}>
          {t("colorLayers.save")}
        </Button>
        <Button disabled={save.isPending} onClick={onCancel}>
          {t("colorLayers.cancel")}
        </Button>
      </div>
    </>
  );

  const title = t(rule ? "colorLayers.rule.editTitle" : "colorLayers.rule.newTitle");
  return (
    <section
      aria-label={title}
      className="flex flex-col gap-4 rounded-lg border border-accent bg-surface p-4"
    >
      {heading && <h3 className="text-lg font-semibold">{title}</h3>}
      <fieldset className="flex flex-col gap-2">
        <legend className="pb-1 text-sm font-medium">{t("colorLayers.rule.what")}</legend>
        <StrongsKeyChips
          label={t("colorLayers.rule.keys")}
          keys={targets.keys}
          onChange={(update) => change((current) => ({ ...current, keys: update(current.keys) }))}
        />
        <ColorRuleChapterBox keys={targets.keys} onToggle={toggleWord} />
        <div className="flex flex-wrap gap-x-5 gap-y-2">
          {COLOR_WORD_CLASSES.map((wordClass) => (
            <Switch
              key={wordClass}
              checked={targets.wordClasses.includes(wordClass)}
              onCheckedChange={(on) =>
                change((current) => ({
                  ...current,
                  wordClasses: toggled(current.wordClasses, wordClass, on),
                }))
              }
            >
              {t(`colorLayers.rule.classes.${wordClass}`)}
            </Switch>
          ))}
        </div>
        {maintainer && targets.keys.length > 0 && (
          <SaveAsGroup
            keys={targets.keys}
            onSaved={(group) =>
              // the numbers now come from the group, so the rule does not list them twice
              change((current) => ({
                ...current,
                keys: current.keys.filter((key) => !group.keys?.includes(key)),
                groupIds: [...current.groupIds, group.id],
              }))
            }
          />
        )}
        <GroupChoice
          chosen={targets.groupIds}
          onChange={(update) =>
            change((current) => ({ ...current, groupIds: update(current.groupIds) }))
          }
        />
      </fieldset>
      <StrongsKeyChips
        label={t("colorLayers.rule.except")}
        keys={targets.excludedKeys}
        onChange={(update) =>
          change((current) => ({ ...current, excludedKeys: update(current.excludedKeys) }))
        }
      />
      <div className="flex flex-wrap items-center gap-3">
        <Select
          label={t("colorLayers.rule.style")}
          value={newStyle ? NEW_STYLE : style ? String(style.id) : ""}
          options={[
            { value: "", label: t("colorLayers.rule.chooseStyle"), disabled: true },
            ...layer.styles.map((other) => ({ value: String(other.id), label: other.name })),
            { value: NEW_STYLE, label: t("colorLayers.rule.newStyle") },
          ]}
          onChange={(value) => {
            addStyle.reset();
            setNewStyle(value === NEW_STYLE);
            if (value !== NEW_STYLE) setStyleId(Number(value));
          }}
        />
        {style && !newStyle && <ColorStyleSample marks={style} />}
      </div>
      {newStyle && (
        <ColorStyleForm
          styles={layer.styles}
          saving={addStyle.isPending}
          error={
            addStyle.isError ? colorErrorMessage(addStyle.error, t("colorLayers.saveFailed")) : ""
          }
          onSave={addStyle.mutate}
          onCancel={() => setNewStyle(false)}
        />
      )}

      {hasTargets && actions(true)}

      {!hasTargets ? (
        <p className="text-sm text-fg-muted">{t("colorLayers.rule.noTargets")}</p>
      ) : (
        <div className="flex flex-col gap-3">
          <h4 className="font-semibold">{t("colorLayers.rule.hits")}</h4>
          <p role="status" className="text-sm text-fg-muted empty:hidden">
            {counting ? t("colorLayers.rule.counting") : ""}
          </p>
          <FormError
            message={
              preview.isError
                ? colorErrorMessage(preview.error, t("colorLayers.rule.previewFailed"))
                : ""
            }
          />
          {data && (
            <>
              <HitCounts data={data} />
              <div className="flex flex-wrap items-center gap-3">
                <Select
                  label={t("colorLayers.rule.book")}
                  value={String(book ?? "")}
                  options={[
                    { value: "", label: t("colorLayers.rule.allBooks") },
                    ...(books ?? []).map((other) => ({
                      value: String(other.id),
                      label: bookName(other, i18n.language),
                    })),
                  ]}
                  onChange={(value) => {
                    setBook(value ? Number(value) : undefined);
                    setPage(1);
                  }}
                />
                <Switch
                  checked={onlyExceptions}
                  onCheckedChange={(on) => {
                    setOnlyExceptions(on);
                    setPage(1);
                  }}
                  className="text-sm"
                >
                  {t("colorLayers.rule.excluded")}
                </Switch>
              </div>
              {data.total === 0 && (
                <p className="text-sm text-fg-muted">{t("colorLayers.rule.noOccurrences")}</p>
              )}
              <ColorRuleHitList
                hits={data.occurrences}
                marks={marks}
                choices={choices}
                onToggle={onToggle}
              />
              {pageCount > 1 && (
                <Pagination page={page} pageCount={pageCount} onPageChange={setPage} />
              )}
            </>
          )}
        </div>
      )}

      {actions(false)}
    </section>
  );
}

const toggled = (classes: ColorWordClass[], wordClass: ColorWordClass, on: boolean) =>
  on ? [...classes, wordClass] : classes.filter((other) => other !== wordClass);

/** Makes a word group of the rule's numbers (roadmap 0045.4). Maintainers only; the group is saved at once. */
function SaveAsGroup({
  keys,
  onSaved,
}: {
  keys: readonly string[];
  onSaved: (group: ColorGroup) => void;
}) {
  const { t } = useTranslation();
  const client = useQueryClient();
  const toast = useToast();
  const [name, setName] = useState<string>();
  const create = useMutation({
    mutationFn: (chosen: string) => colorGroupApi.create({ name: chosen, keys: [...keys] }),
    onSuccess: (group) => {
      // the list first: the chip of the group needs its name
      client.setQueryData<ColorGroup[]>(colorGroupKeys.list, (groups) => [
        ...(groups ?? []),
        group,
      ]);
      void client.invalidateQueries({ queryKey: colorGroupKeys.list });
      toast.show(t("colorGroups.saved", { name: group.name }));
      setName(undefined);
      onSaved(group);
    },
  });

  if (name === undefined) {
    return (
      <Button size="sm" className="self-start" onClick={() => setName("")}>
        {t("colorLayers.rule.saveAsGroup")}
      </Button>
    );
  }
  return (
    <div className="flex flex-col gap-2 rounded-md border border-border bg-bg p-3 md:max-w-md">
      <TextField
        label={t("colorGroups.name")}
        value={name}
        maxLength={60}
        required={false}
        onChange={setName}
      />
      <FormError
        message={create.isError ? describeApiError(create.error, t("colorGroups.saveFailed")) : ""}
      />
      <div className="flex flex-wrap gap-2">
        <Button
          size="sm"
          variant="primary"
          disabled={create.isPending || !name.trim()}
          onClick={() => create.mutate(name.trim())}
        >
          {t("colorLayers.rule.createGroup")}
        </Button>
        <Button size="sm" disabled={create.isPending} onClick={() => setName(undefined)}>
          {t("colorLayers.cancel")}
        </Button>
      </div>
    </div>
  );
}

/** The word groups of the rule, and the choice that adds one; nothing while there is no group. */
function GroupChoice({
  chosen,
  onChange,
}: {
  chosen: readonly number[];
  onChange: (update: (ids: number[]) => number[]) => void;
}) {
  const { t } = useTranslation();
  const groups = useColorGroups().data;
  const { remove } = useStableCallbacks({
    remove: (group: number) => onChange((ids) => ids.filter((id) => id !== group)),
  });
  if (!groups?.length) return null;
  const open = groups.filter((group) => !chosen.includes(group.id));
  return (
    <div className="flex flex-col gap-2">
      {open.length > 0 && (
        <Select
          label={t("colorLayers.rule.group")}
          value=""
          options={[
            { value: "", label: t("colorLayers.rule.addGroup"), disabled: true },
            ...open.map((group) => ({ value: String(group.id), label: group.name })),
          ]}
          onChange={(value) => onChange((ids) => [...ids, Number(value)])}
        />
      )}
      {chosen.length > 0 && (
        <ul className="flex flex-wrap gap-2" aria-label={t("colorLayers.rule.group")}>
          {groups
            .filter((group) => chosen.includes(group.id))
            .map((group) => (
              <GroupChip key={group.id} id={group.id} name={group.name} onRemove={remove} />
            ))}
        </ul>
      )}
    </div>
  );
}

const GroupChip = memo(function GroupChip({
  id,
  name,
  onRemove,
}: {
  id: number;
  name: string;
  onRemove: (id: number) => void;
}) {
  const { t } = useTranslation();
  return (
    <li className="flex items-center gap-1 rounded-md border border-border bg-bg py-0.5 pr-1 pl-2 text-sm">
      <Link to={`/color-groups/${id}`} className="text-accent hover:underline">
        {name}
      </Link>
      <Button
        size="sm"
        variant="ghost"
        aria-label={t("colorLayers.rule.removeGroup", { name })}
        onClick={() => onRemove(id)}
      >
        <span aria-hidden="true">✕</span>
      </Button>
    </li>
  );
});

/** Source and German words per testament and per Strong's number, and the notice about a testament without a hit. */
const HitCounts = memo(function HitCounts({ data }: { data: ColorRulePreview }) {
  const { t } = useTranslation();
  const [all, setAll] = useState(false);
  const { oldTestament, newTestament } = data;
  const keys = useMemo(() => [...data.keys].sort((a, b) => b.sourceWords - a.sourceWords), [data]);
  const counts = (count: { sourceWords: number; germanWords: number }) =>
    t("colorLayers.rule.counts", {
      source: count.sourceWords,
      german: count.germanWords,
    });
  const notice =
    oldTestament.sourceWords === 0 && newTestament.sourceWords === 0
      ? undefined
      : oldTestament.sourceWords === 0
        ? "noOldTestament"
        : newTestament.sourceWords === 0
          ? "noNewTestament"
          : undefined;
  return (
    <div className="flex flex-col gap-2 text-sm">
      <dl className="flex flex-wrap gap-x-6 gap-y-1">
        {(["oldTestament", "newTestament"] as const).map((testament) => (
          <div key={testament} className="flex gap-2">
            <dt className="font-medium">{t(`colorLayers.rule.${testament}`)}</dt>
            <dd>{counts(data[testament])}</dd>
          </div>
        ))}
      </dl>
      {notice && <p>{t(`colorLayers.rule.${notice}`)}</p>}
      {keys.length > 0 && (
        <>
          <ul
            className="grid gap-x-6 gap-y-0.5 text-fg-muted md:grid-cols-2"
            aria-label={t("colorLayers.rule.perKey")}
          >
            {(all ? keys : keys.slice(0, KEY_ROWS)).map((key) => (
              <li key={key.strongs}>
                <span className="text-fg">{key.strongs}</span>: {counts(key)}
              </li>
            ))}
          </ul>
          {keys.length > KEY_ROWS && (
            <Button size="sm" variant="ghost" className="self-start" onClick={() => setAll(!all)}>
              {all
                ? t("colorLayers.rule.fewerKeys")
                : t("colorLayers.rule.allKeys", { count: keys.length })}
            </Button>
          )}
        </>
      )}
    </div>
  );
});
