import { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { describeApiError } from "@/lib/api";
import { type AiKeyItem, type AiKeyList, aiKeysApi } from "@/lib/auth/api";
import { Button } from "./Button";
import { Dialog } from "./Dialog";
import { EmptyState } from "./EmptyState";
import { FormError } from "./FormError";
import { StatusBadge, type StatusTone } from "./StatusBadge";
import { TextField } from "./TextField";

type KeyStatus = "notRequired" | "missing" | "stored" | "rejected" | "unreadable" | "hostChanged";

const TONES: Record<KeyStatus, StatusTone> = {
  notRequired: "neutral",
  missing: "neutral",
  stored: "ok",
  rejected: "error",
  unreadable: "warning",
  hostChanged: "warning",
};

/** States a run hit (roadmap 0032.6f); replacing the key clears them. */
const FAILED: KeyStatus[] = ["rejected", "unreadable", "hostChanged"];

function keyStatus(item: AiKeyItem): KeyStatus {
  if (!item.keyRequired) return "notRequired";
  if (!item.hasKey) return "missing";
  if (item.lastFailure === "rejected") return "rejected";
  if (item.lastFailure === "unreadable") return "unreadable";
  if (item.lastFailure === "host_changed") return "hostChanged";
  return "stored";
}

/**
 * The signed-in maintainer's own AI keys, one row per configured agent profile (roadmap 0032.2f/3f):
 * status, last four characters and dates; store, replace or remove a key. A key a run could not use
 * (rejected by the provider, unreadable, profile on another host) shows the date and the hint to
 * replace it (0032.6f). The key is write-only: the
 * field is never pre-filled and cleared after saving.
 */
export function AiKeyManager() {
  const { t, i18n } = useTranslation();
  const [data, setData] = useState<AiKeyList>();
  const [loadError, setLoadError] = useState("");
  const [editing, setEditing] = useState<string>();
  const [removing, setRemoving] = useState<string>();
  const [apiKey, setApiKey] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    try {
      setData(await aiKeysApi.list());
      setLoadError("");
    } catch {
      setLoadError(t("account.aiKeys.loadFailed"));
    }
  }, [t]);

  useEffect(() => {
    void load();
  }, [load]);

  const day = (value: string) => {
    const date = new Date(value);
    return date.toDateString() === new Date().toDateString()
      ? t("account.aiKeys.today")
      : date.toLocaleDateString(i18n.language);
  };

  function replaceItem(item: AiKeyItem) {
    setData((current) =>
      current
        ? { ...current, items: current.items.map((i) => (i.profile === item.profile ? item : i)) }
        : current,
    );
  }

  function closeForm() {
    setEditing(undefined);
    setApiKey("");
  }

  async function save(profile: string) {
    setError("");
    setBusy(true);
    try {
      replaceItem(await aiKeysApi.set(profile, apiKey.trim()));
      closeForm();
    } catch (err) {
      setError(describeApiError(err, t("account.aiKeys.saveFailed")));
    } finally {
      setApiKey("");
      setBusy(false);
    }
  }

  async function remove(profile: string) {
    setError("");
    setBusy(true);
    try {
      await aiKeysApi.remove(profile);
      setRemoving(undefined);
      await load();
    } catch {
      setRemoving(undefined);
      setError(t("account.aiKeys.removeFailed"));
    } finally {
      setBusy(false);
    }
  }

  if (loadError) return <FormError message={loadError} />;
  if (!data) return <p className="text-sm text-fg-muted">{t("auth.loading")}</p>;
  if (!data.storageEnabled) {
    return (
      <EmptyState title={t("account.aiKeys.disabledTitle")}>
        {t("account.aiKeys.disabledBody")}
      </EmptyState>
    );
  }

  return (
    <div className="flex flex-col gap-4">
      <p className="text-sm text-fg-muted">{t("account.aiKeys.intro")}</p>
      <FormError message={error} />
      {data.items.length === 0 ? (
        <p className="text-sm text-fg-muted">{t("account.aiKeys.empty")}</p>
      ) : (
        <ul className="flex flex-col divide-y divide-border rounded-md border border-border">
          {data.items.map((item) => {
            const status = keyStatus(item);
            const meta = [
              item.last4 && `…${item.last4}`,
              item.createdAt && t("account.aiKeys.created", { date: day(item.createdAt) }),
              item.lastUsedAt && t("account.aiKeys.lastUsed", { date: day(item.lastUsedAt) }),
            ].filter(Boolean);
            return (
              <li key={item.profile} className="flex flex-col gap-3 p-3">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <div className="min-w-0">
                    <p className="truncate font-medium">{item.profile}</p>
                    <p className="truncate text-sm text-fg-muted">
                      {item.kind} · {item.host}
                    </p>
                  </div>
                  <StatusBadge tone={TONES[status]}>
                    {status === "rejected" && item.lastFailedAt
                      ? t("account.aiKeys.rejectedOn", {
                          date: new Date(item.lastFailedAt).toLocaleDateString(i18n.language),
                        })
                      : t(`account.aiKeys.status.${status}`)}
                  </StatusBadge>
                </div>
                {meta.length > 0 && <p className="text-sm text-fg-muted">{meta.join(" · ")}</p>}
                {FAILED.includes(status) && (
                  <p className="text-sm text-fg-muted">{t(`account.aiKeys.hint.${status}`)}</p>
                )}
                {item.keyRequired && editing !== item.profile && (
                  <div className="flex flex-wrap gap-2">
                    <Button
                      size="sm"
                      onClick={() => {
                        setError("");
                        setApiKey("");
                        setEditing(item.profile);
                      }}
                    >
                      {item.hasKey ? t("account.aiKeys.replace") : t("account.aiKeys.store")}
                    </Button>
                    {item.hasKey && (
                      <Button size="sm" variant="ghost" onClick={() => setRemoving(item.profile)}>
                        {t("account.aiKeys.remove")}
                      </Button>
                    )}
                  </div>
                )}
                {editing === item.profile && (
                  <form
                    className="flex flex-col gap-3"
                    onSubmit={(event) => {
                      event.preventDefault();
                      void save(item.profile);
                    }}
                  >
                    <TextField
                      type="password"
                      autoComplete="off"
                      spellCheck={false}
                      label={t("account.aiKeys.keyLabel", { profile: item.profile })}
                      value={apiKey}
                      onChange={setApiKey}
                      minLength={16}
                      maxLength={512}
                    />
                    <div className="flex flex-wrap gap-2">
                      <Button type="submit" variant="primary" size="sm" disabled={busy}>
                        {busy ? t("account.aiKeys.saving") : t("account.aiKeys.save")}
                      </Button>
                      <Button size="sm" variant="ghost" onClick={closeForm}>
                        {t("account.aiKeys.cancel")}
                      </Button>
                    </div>
                  </form>
                )}
              </li>
            );
          })}
        </ul>
      )}
      <Dialog
        open={removing !== undefined}
        onClose={() => setRemoving(undefined)}
        dismissible={!busy}
        title={t("account.aiKeys.confirmTitle")}
        footer={
          <>
            <Button variant="ghost" disabled={busy} onClick={() => setRemoving(undefined)}>
              {t("account.aiKeys.cancel")}
            </Button>
            <Button
              variant="primary"
              disabled={busy}
              onClick={() => removing && void remove(removing)}
            >
              {t("account.aiKeys.remove")}
            </Button>
          </>
        }
      >
        <p>{t("account.aiKeys.confirmBody", { profile: removing ?? "" })}</p>
      </Dialog>
    </div>
  );
}
