import { useTranslation } from "react-i18next";
import { Navigate } from "react-router";
import { AiKeyManager } from "@/components/AiKeyManager";
import { AuthCard } from "@/components/AuthCard";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";

/** Own AI keys per agent profile (roadmap 0032.2f/3f); Admin/Maintainer only, others get the role notice. */
export function AiKeysPage() {
  const { t } = useTranslation();
  const { status, user } = useAuth();

  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;

  return (
    <AuthCard title={t("account.aiKeys.title")}>
      {hasWriteRole(user) ? (
        <AiKeyManager />
      ) : (
        <p role="alert" className="text-fg-muted">
          {t("account.aiKeys.roleNotice")}
        </p>
      )}
    </AuthCard>
  );
}
