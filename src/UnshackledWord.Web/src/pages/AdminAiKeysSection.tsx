import { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { StatusBadge } from "@/components/StatusBadge";
import { type AiKeyRewrapResult, type AiKeyStorageStatus, adminAiKeysApi } from "@/lib/admin/users";

/** Admin section on the users page: master key rotation state and the "re-encrypt" action (roadmap 0032.9f). */
export function AdminAiKeysSection() {
  const { t } = useTranslation();
  const [status, setStatus] = useState<AiKeyStorageStatus>();
  const [error, setError] = useState("");
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<AiKeyRewrapResult>();

  // biome-ignore lint/correctness/useExhaustiveDependencies: t is stable per language
  const load = useCallback((signal?: AbortSignal) => {
    adminAiKeysApi
      .status(signal)
      .then((response) => {
        setStatus(response);
        setError("");
      })
      .catch(() => {
        if (!signal?.aborted) setError(t("admin.aiKeys.loadFailed"));
      });
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    load(controller.signal);
    return () => controller.abort();
  }, [load]);

  const rewrap = async () => {
    setBusy(true);
    setError("");
    try {
      setResult(await adminAiKeysApi.rewrap());
      load();
    } catch {
      setError(t("admin.aiKeys.failed"));
    } finally {
      setBusy(false);
    }
  };
  const close = () => {
    setConfirming(false);
    setResult(undefined);
  };

  return (
    <section className="flex flex-col gap-3 border-t border-border pt-4">
      <h2 className="text-xl font-semibold">{t("admin.aiKeys.title")}</h2>
      <p className="text-sm text-fg-muted">{t("admin.aiKeys.intro")}</p>
      <FormError message={error} />
      {status && (
        <>
          <p className="flex flex-wrap items-center gap-2 text-sm">
            <span className="text-fg-muted">{t("admin.aiKeys.storage")}</span>
            <StatusBadge tone={status.storageEnabled ? "ok" : "warning"}>
              {status.storageEnabled ? t("admin.aiKeys.enabled") : t("admin.aiKeys.disabled")}
            </StatusBadge>
            {status.activeKeyId && (
              <span>
                {t("admin.aiKeys.activeKey")}: <strong>{status.activeKeyId}</strong>
              </span>
            )}
          </p>
          {status.rowsPerMasterKey.length > 0 && (
            <table
              className="w-full max-w-xl text-left text-sm"
              aria-label={t("admin.aiKeys.perKey")}
            >
              <thead className="text-fg-muted">
                <tr className="border-b border-border">
                  <th className="py-2 pr-4 font-medium">{t("admin.aiKeys.masterKey")}</th>
                  <th className="py-2 pr-4 font-medium">{t("admin.aiKeys.rows")}</th>
                  <th className="py-2 font-medium">{t("admin.users.status")}</th>
                </tr>
              </thead>
              <tbody>
                {status.rowsPerMasterKey.map((row) => (
                  <tr key={row.masterKeyId} className="border-b border-border">
                    <td className="py-2 pr-4">{row.masterKeyId}</td>
                    <td className="py-2 pr-4">{row.rows}</td>
                    <td className="py-2">
                      {row.active && (
                        <StatusBadge tone="ok">{t("admin.aiKeys.active")}</StatusBadge>
                      )}
                      {!row.configured && (
                        <StatusBadge tone="warning">{t("admin.aiKeys.notConfigured")}</StatusBadge>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
          <h3 className="font-medium">{t("admin.aiKeys.users")}</h3>
          {status.users.length === 0 ? (
            <p className="text-sm text-fg-muted">{t("admin.aiKeys.noUsers")}</p>
          ) : (
            <ul className="flex flex-col gap-1 text-sm">
              {status.users.map((user) => (
                <li key={user.userId}>
                  <span className="font-medium">{user.displayName}</span>:{" "}
                  {user.profiles.map((p) => p.profile).join(", ")}
                </li>
              ))}
            </ul>
          )}
          <div className="flex flex-wrap items-center gap-3">
            <Button
              variant="primary"
              disabled={!status.storageEnabled || status.rowsToRewrap === 0}
              onClick={() => setConfirming(true)}
            >
              {t("admin.aiKeys.rewrap")}
            </Button>
            <span className="text-sm text-fg-muted">
              {t("admin.aiKeys.toRewrap", { count: status.rowsToRewrap })}
            </span>
          </div>
        </>
      )}
      <Dialog
        open={confirming}
        onClose={close}
        dismissible={!busy}
        title={result ? t("admin.aiKeys.resultTitle") : t("admin.aiKeys.confirmTitle")}
        footer={
          result ? (
            <Button variant="primary" onClick={close}>
              {t("admin.aiKeys.close")}
            </Button>
          ) : (
            <>
              <Button variant="ghost" disabled={busy} onClick={close}>
                {t("admin.aiKeys.cancel")}
              </Button>
              <Button variant="primary" disabled={busy} onClick={() => void rewrap()}>
                {busy ? t("admin.aiKeys.running") : t("admin.aiKeys.rewrap")}
              </Button>
            </>
          )
        }
      >
        {result ? (
          <ul className="flex flex-col gap-1">
            <li>{t("admin.aiKeys.rewrapped", { count: result.rewrapped })}</li>
            <li>{t("admin.aiKeys.skipped", { count: result.skipped })}</li>
            <li>{t("admin.aiKeys.failedRows", { count: result.failed })}</li>
            <li>{t("admin.aiKeys.remaining", { count: result.remaining })}</li>
          </ul>
        ) : (
          <p>
            {t("admin.aiKeys.confirmBody", {
              count: status?.rowsToRewrap ?? 0,
              key: status?.activeKeyId ?? "",
            })}
          </p>
        )}
      </Dialog>
    </section>
  );
}
