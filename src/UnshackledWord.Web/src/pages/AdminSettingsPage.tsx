import { useCallback, useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { RequireRole } from "@/components/RequireRole";
import { TextField } from "@/components/TextField";
import { type AgentTokenCap, adminSettingsApi } from "@/lib/admin/settings";

/** The typed cap: a whole number from 1 to `max`, otherwise null. */
function parseCap(text: string, max: number): number | null {
  const value = Number(text);
  return text.trim() !== "" && Number.isSafeInteger(value) && value >= 1 && value <= max
    ? value
    : null;
}

/**
 * Admin setting "Token-Obergrenze je KI-Lauf" (`GET/PUT api/admin/settings/agent-token-cap`): number field, save, reset to the profile caps; shows the cap in
 * effect and the configured caps of the profiles and models it replaces.
 */
function AdminTokenCapSection() {
  const { t, i18n } = useTranslation();
  const [setting, setSetting] = useState<AgentTokenCap>();
  const [text, setText] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [saved, setSaved] = useState(false);
  const number = (value: number) => value.toLocaleString(i18n.language);

  const apply = useCallback((response: AgentTokenCap) => {
    setSetting(response);
    setText(response.value === undefined ? "" : String(response.value));
  }, []);

  // biome-ignore lint/correctness/useExhaustiveDependencies: t is stable per language
  useEffect(() => {
    const controller = new AbortController();
    adminSettingsApi
      .tokenCap(controller.signal)
      .then(apply)
      .catch(() => {
        if (!controller.signal.aborted) setError(t("admin.settings.tokenCap.loadFailed"));
      });
    return () => controller.abort();
  }, [apply]);

  const save = async (value: number | null) => {
    setBusy(true);
    setError("");
    setSaved(false);
    try {
      apply(await adminSettingsApi.setTokenCap(value));
      setSaved(true);
    } catch {
      setError(t("admin.settings.tokenCap.saveFailed"));
    } finally {
      setBusy(false);
    }
  };

  const max = setting?.max ?? 1_000_000_000_000;
  const cap = parseCap(text, max);

  return (
    <section className="flex flex-col gap-3" data-testid="admin-token-cap">
      <h2 className="text-xl font-semibold">{t("admin.settings.tokenCap.title")}</h2>
      <p className="text-sm text-fg-muted">{t("admin.settings.tokenCap.intro")}</p>
      <FormError message={error} />
      {setting && (
        <>
          <p className="text-sm" role="status">
            {setting.value === undefined
              ? t("admin.settings.tokenCap.effectiveProfile")
              : t("admin.settings.tokenCap.effective", { value: number(setting.value) })}
            {setting.value !== undefined && setting.updatedAt ? (
              <span className="text-fg-muted">
                {" · "}
                {t("admin.settings.tokenCap.updatedAt", {
                  date: new Date(setting.updatedAt).toLocaleString(i18n.language),
                })}
              </span>
            ) : null}
          </p>
          <div className="flex flex-wrap items-end gap-3">
            <TextField
              type="number"
              size="sm"
              label={t("admin.settings.tokenCap.label")}
              min={1}
              max={max}
              value={text}
              onChange={(value) => {
                setText(value);
                setSaved(false);
              }}
              invalid={text.trim() !== "" && cap === null}
              disabled={busy}
            />
            <Button
              variant="primary"
              size="sm"
              disabled={busy || cap === null || cap === setting.value}
              onClick={() => {
                if (cap !== null) void save(cap);
              }}
            >
              {busy ? t("admin.settings.tokenCap.saving") : t("admin.settings.tokenCap.save")}
            </Button>
            <Button
              variant="secondary"
              size="sm"
              disabled={busy || setting.value === undefined}
              onClick={() => void save(null)}
            >
              {t("admin.settings.tokenCap.reset")}
            </Button>
          </div>
          {text.trim() !== "" && cap === null ? (
            <span className="text-sm text-fg-muted">
              {t("admin.settings.tokenCap.invalid", { max: number(max) })}
            </span>
          ) : null}
          {saved ? (
            <span className="text-sm text-fg-muted">{t("admin.settings.tokenCap.saved")}</span>
          ) : null}
          <h3 className="font-medium">{t("admin.settings.tokenCap.defaults")}</h3>
          <table
            className="w-full max-w-xl text-left text-sm"
            aria-label={t("admin.settings.tokenCap.defaults")}
          >
            <thead className="text-fg-muted">
              <tr className="border-b border-border">
                <th className="py-2 pr-4 font-medium">{t("admin.settings.tokenCap.profile")}</th>
                <th className="py-2 pr-4 font-medium">{t("admin.settings.tokenCap.model")}</th>
                <th className="py-2 font-medium">{t("admin.settings.tokenCap.cap")}</th>
              </tr>
            </thead>
            <tbody className="tabular-nums">
              {setting.profileDefaults.map((row) => (
                <tr key={`${row.profile}-${row.model ?? ""}`} className="border-b border-border">
                  <td className="py-2 pr-4">{row.profile}</td>
                  <td className="py-2 pr-4">
                    {row.model ?? t("admin.settings.tokenCap.allModels")}
                  </td>
                  <td className="py-2">
                    {row.maxTokensPerRun === undefined
                      ? t("admin.settings.tokenCap.noCap")
                      : number(row.maxTokensPerRun)}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
    </section>
  );
}

/** Admin-only runtime settings (gear menu "Einstellungen"); anonymous users go to sign-in, others see a 403 note. */
export function AdminSettingsPage() {
  const { t } = useTranslation();

  return (
    <section className="mx-auto flex w-full max-w-4xl flex-col gap-4 p-4">
      <h1 className="text-2xl font-semibold">{t("admin.settings.title")}</h1>
      <RequireRole requires="admin">
        <AdminTokenCapSection />
      </RequireRole>
    </section>
  );
}
