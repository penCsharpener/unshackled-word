import { useMutation, useQueries, useQueryClient } from "@tanstack/react-query";
import { type FormEvent, useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, Navigate, useNavigate, useParams } from "react-router";
import { Button } from "@/components/Button";
import { ColorRuleChapterBox } from "@/components/ColorRuleChapterBox";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { StrongsKeyChips } from "@/components/StrongsKeyChips";
import { TextField } from "@/components/TextField";
import { useToast } from "@/components/Toast";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import { colorLayerKeys } from "@/lib/colorLayers/api";
import { toggleKeys } from "@/lib/colorLayers/chapterKeys";
import {
  type ColorGroup,
  colorGroupApi,
  colorGroupKeys,
  useColorGroup,
} from "@/lib/colorLayers/groups";
import { strongsQuery } from "@/lib/colorLayers/queries";

/** One word group (`/color-groups/:id`, `new` for a new one): maintainers edit it, everyone else reads it. */
export function ColorGroupPage() {
  const { t } = useTranslation();
  const { id } = useParams();
  const { status, user } = useAuth();
  const maintainer = hasWriteRole(user);
  const creating = id === "new";
  const query = useColorGroup(Number(id), !creating);

  if (creating && status !== "loading" && !maintainer) {
    return <Navigate to="/color-groups" replace />;
  }

  return (
    <section className="mx-auto flex w-full max-w-3xl flex-col gap-4 md:p-4">
      <Link to="/color-groups" className="text-sm text-accent hover:underline">
        {t("colorGroups.back")}
      </Link>
      <FormError
        message={query.isError ? describeApiError(query.error, t("colorGroups.loadFailed")) : ""}
      />
      {!creating && query.isPending && (
        <p className="text-sm text-fg-muted">{t("colorGroups.loading")}</p>
      )}
      {creating && maintainer && <GroupForm key="new" />}
      {query.data &&
        (maintainer ? (
          <GroupForm key={query.data.id} group={query.data} />
        ) : (
          <GroupView group={query.data} />
        ))}
    </section>
  );
}

/** The draft of a group stays in here. */
function GroupForm({ group }: { group?: ColorGroup }) {
  const { t } = useTranslation();
  const client = useQueryClient();
  const navigate = useNavigate();
  const toast = useToast();
  const [name, setName] = useState(group?.name ?? "");
  const [description, setDescription] = useState(group?.description ?? "");
  const [keys, setKeys] = useState<string[]>(() => group?.keys ?? []);
  const [confirming, setConfirming] = useState(false);
  const [nameMissing, setNameMissing] = useState(false);

  const save = useMutation({
    mutationFn: () => {
      const body = { name: name.trim(), description: description.trim() || undefined, keys };
      return group ? colorGroupApi.update(group.id, body) : colorGroupApi.create(body);
    },
    onSuccess: (saved) => {
      client.setQueryData(colorGroupKeys.detail(saved.id), saved);
      void client.invalidateQueries({ queryKey: colorGroupKeys.list });
      // rules that use the group now colour other words
      void client.invalidateQueries({ queryKey: colorLayerKeys.all });
      toast.show(t("colorGroups.saved", { name: saved.name }));
      if (!group) navigate(`/color-groups/${saved.id}`, { replace: true });
    },
  });
  const remove = useMutation({
    mutationFn: (id: number) => colorGroupApi.remove(id),
    onSuccess: () => {
      toast.show(t("colorGroups.deleted", { name: group?.name }));
      navigate("/color-groups", { replace: true });
      if (group) client.removeQueries({ queryKey: colorGroupKeys.detail(group.id) });
      void client.invalidateQueries({ queryKey: colorGroupKeys.list });
    },
  });

  const onToggle = useCallback(
    (words: readonly string[]) => setKeys((current) => toggleKeys(current, words)),
    [],
  );

  function submit(event: FormEvent) {
    event.preventDefault();
    const missing = !name.trim();
    setNameMissing(missing);
    if (!missing) save.mutate();
  }

  return (
    <div className="flex flex-col gap-4">
      <h1 className="break-words text-2xl font-semibold">{group?.name ?? t("colorGroups.new")}</h1>
      {/* the search and the chapter box stay outside: Enter in them must not save */}
      <form id="color-group" onSubmit={submit} className="flex flex-col gap-3" noValidate>
        <TextField
          label={t("colorGroups.name")}
          value={name}
          maxLength={60}
          invalid={nameMissing}
          onChange={(value) => {
            setName(value);
            setNameMissing(false);
          }}
        />
        <FormError message={nameMissing ? t("colorGroups.nameMissing") : ""} />
        <TextField
          label={t("colorGroups.description")}
          value={description}
          maxLength={500}
          multiline
          rows={3}
          required={false}
          onChange={setDescription}
        />
      </form>
      <StrongsKeyChips label={t("colorGroups.keys")} keys={keys} onChange={setKeys} />
      <ColorRuleChapterBox keys={keys} onToggle={onToggle} />
      <FormError
        message={save.isError ? describeApiError(save.error, t("colorGroups.saveFailed")) : ""}
      />
      <div className="flex flex-wrap items-center gap-2">
        <Button type="submit" form="color-group" variant="primary" disabled={save.isPending}>
          {t("colorLayers.save")}
        </Button>
        {group && (
          <Button disabled={group.ruleCount > 0} onClick={() => setConfirming(true)}>
            {t("colorLayers.delete")}
          </Button>
        )}
        {!!group?.ruleCount && (
          <p className="text-sm text-fg-muted">
            {t("colorGroups.inUse", { count: group.ruleCount })}
          </p>
        )}
      </div>
      {group && <UsedBy group={group} />}
      {group && (
        <Dialog
          open={confirming}
          onClose={() => setConfirming(false)}
          dismissible={!remove.isPending}
          title={t("colorGroups.deleteTitle")}
          footer={
            <>
              <Button
                variant="primary"
                disabled={remove.isPending}
                onClick={() => remove.mutate(group.id)}
              >
                {t("colorLayers.delete")}
              </Button>
              <Button disabled={remove.isPending} onClick={() => setConfirming(false)}>
                {t("colorLayers.cancel")}
              </Button>
            </>
          }
        >
          <p className="break-words">{t("colorGroups.deleteText", { name: group.name })}</p>
          <FormError
            message={
              remove.isError ? describeApiError(remove.error, t("colorGroups.deleteFailed")) : ""
            }
          />
        </Dialog>
      )}
    </div>
  );
}

function GroupView({ group }: { group: ColorGroup }) {
  const { t } = useTranslation();
  const keys = group.keys ?? [];
  const entries = useQueries({ queries: keys.map(strongsQuery) });
  return (
    <div className="flex flex-col gap-3">
      <h1 className="break-words text-2xl font-semibold">{group.name}</h1>
      {group.description && <p className="break-words">{group.description}</p>}
      {keys.length === 0 ? (
        <p className="text-sm text-fg-muted">{t("colorGroups.noWords")}</p>
      ) : (
        <ul className="flex flex-wrap gap-2" aria-label={t("colorGroups.keys")}>
          {keys.map((key, index) => (
            <li key={key} className="rounded-md border border-border px-2 py-1 text-sm">
              <Link
                to={`/bible/strongs/${encodeURIComponent(key)}`}
                title={key}
                className="font-original text-accent hover:underline"
              >
                {entries[index]?.data?.lemma || key}
              </Link>
            </li>
          ))}
        </ul>
      )}
      <UsedBy group={group} />
    </div>
  );
}

/** The layers whose rules use the group: a change of it colours them anew. */
function UsedBy({ group }: { group: ColorGroup }) {
  const { t } = useTranslation();
  if (!group.layers?.length) return null;
  return (
    <section aria-labelledby="color-group-used-by" className="flex flex-col gap-1 text-sm">
      <h2 id="color-group-used-by" className="font-medium">
        {t("colorGroups.usedByTitle")}
      </h2>
      <ul className="flex flex-col gap-1">
        {group.layers.map((layer) => (
          <li key={layer.id} className="break-words">
            <Link to={`/color-layers/${layer.id}`} className="text-accent hover:underline">
              {layer.name}
            </Link>{" "}
            <span className="text-fg-muted">
              ({t("colorGroups.usedBy", { count: layer.ruleCount })})
            </span>
          </li>
        ))}
      </ul>
    </section>
  );
}
