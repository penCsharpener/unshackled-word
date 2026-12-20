import { type FormEvent, useState } from "react";
import { useTranslation } from "react-i18next";
import { Navigate } from "react-router";
import { AuthCard } from "@/components/AuthCard";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { TextField } from "@/components/TextField";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { authApi } from "@/lib/auth/api";

/** Logged-in users change their own password; the session stays valid afterwards. */
export function ChangePasswordPage() {
  const { t } = useTranslation();
  const { status } = useAuth();
  const [current, setCurrent] = useState("");
  const [password, setPassword] = useState("");
  const [confirm, setConfirm] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState("");
  const [done, setDone] = useState(false);

  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    setError("");
    setDone(false);
    if (password !== confirm) {
      setError(t("auth.changePassword.mismatch"));
      return;
    }
    setSubmitting(true);
    try {
      await authApi.changePassword(current, password);
      setCurrent("");
      setPassword("");
      setConfirm("");
      setDone(true);
    } catch (err) {
      setError(describeApiError(err, t("auth.changePassword.fallback")));
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <AuthCard title={t("auth.changePassword.title")}>
      <form className="flex flex-col gap-4" onSubmit={onSubmit}>
        <TextField
          label={t("auth.changePassword.current")}
          type="password"
          autoComplete="current-password"
          value={current}
          onChange={setCurrent}
        />
        <TextField
          label={t("auth.changePassword.new")}
          type="password"
          autoComplete="new-password"
          value={password}
          onChange={setPassword}
        />
        <p className="text-xs text-fg-muted">{t("auth.changePassword.hint")}</p>
        <TextField
          label={t("auth.changePassword.confirm")}
          type="password"
          autoComplete="new-password"
          value={confirm}
          onChange={setConfirm}
        />
        <FormError message={error} />
        {done && <p className="text-sm">{t("auth.changePassword.done")}</p>}
        <Button type="submit" variant="primary" disabled={submitting}>
          {submitting ? t("auth.sending") : t("auth.changePassword.submit")}
        </Button>
      </form>
    </AuthCard>
  );
}
