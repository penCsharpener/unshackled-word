import { useTranslation } from "react-i18next";
import { useAuth } from "@/lib/auth/AuthContext";
import type { HeaderMenuItem } from "./HeaderMenu";

/**
 * Entries of the "Administration" section of the header menu (`UserMenu`); empty unless the user has
 * the admin role.
 */
export function useAdminMenuItems(): HeaderMenuItem[] {
  const { t } = useTranslation();
  const { user } = useAuth();

  if (!user?.roles?.some((role) => role.toLowerCase() === "admin")) return [];

  const section = t("admin.menu.label");
  return [
    { key: "setup", to: "/edit/setup", label: t("admin.setup.menu"), section },
    { key: "users", to: "/admin/users", label: t("admin.users.menu"), section },
    { key: "new", to: "/admin/users/new", label: t("admin.users.create"), section },
    { key: "invitations", to: "/admin/invitations", label: t("admin.invitations.menu"), section },
    { key: "log", to: "/admin/log", label: t("admin.log.menu"), section },
    { key: "settings", to: "/admin/settings", label: t("admin.settings.menu"), section },
  ];
}
