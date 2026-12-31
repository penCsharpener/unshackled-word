import { useTranslation } from "react-i18next";
import { useAuth } from "@/lib/auth/AuthContext";
import { headerItems } from "@/lib/nav/navItems";
import type { HeaderMenuItem } from "./HeaderMenu";

/**
 * Entries of the "Administration" section of the header menu (`UserMenu`); empty unless the user has
 * the admin role.
 */
export function useAdminMenuItems(): HeaderMenuItem[] {
  const { t } = useTranslation();
  const { user } = useAuth();

  const section = t("admin.menu.label");
  return headerItems("admin", user).map(({ key, to, label }) => ({
    key,
    to,
    label: t(label),
    section,
  }));
}
