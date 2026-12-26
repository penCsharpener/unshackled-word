import { useTranslation } from "react-i18next";
import { Link, useNavigate } from "react-router";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import { useAdminMenuItems } from "./AdminMenu";
import { Button, buttonClasses } from "./Button";
import { HeaderMenu, type HeaderMenuItem } from "./HeaderMenu";
import { LanguageSwitch } from "./LanguageSwitch";
import { ThemeToggle } from "./ThemeToggle";

const ICON_CLASSES = "size-5";

/**
 * Header menu behind the hamburger icon at the top right: a toolbar row with the language switch, the
 * theme toggle and, while logged out, an icon-only sign-in link; when logged in the user's pages, the
 * admin section (admins only) and sign out.
 */
export function UserMenu() {
  const { t } = useTranslation();
  const { status, user, logout } = useAuth();
  const navigate = useNavigate();
  const adminItems = useAdminMenuItems();
  const account = status !== "loading" && status !== "anonymous" ? user : null;

  const items: HeaderMenuItem[] = [];
  if (account) {
    items.push(
      { key: "reading", to: "/reading", label: t("reading.overview.nav") },
      { key: "notes", to: "/notes", label: t("notes.mine.nav") },
      { key: "passkeys", to: "/account/passkeys", label: t("auth.passkeys.title") },
      { key: "password", to: "/account/password", label: t("auth.changePassword.title") },
    );
    if (hasWriteRole(account)) {
      items.push({ key: "aiKeys", to: "/account/ai-keys", label: t("account.aiKeys.title") });
    }
    items.push({ key: "lemmas", to: "/edit/lemmas", label: t("lemmas.menu") });
    if (hasWriteRole(account)) {
      items.push(
        { key: "vocab", to: "/edit/vocab", label: t("vocab.editor.nav") },
        { key: "quality", to: "/edit/quality", label: t("quality.nav") },
        { key: "maintainer", to: "/edit/maintainer", label: t("maintainer.nav") },
        { key: "proposals", to: "/edit/proposals", label: t("agent.proposals.nav") },
        { key: "replace", to: "/edit/revision/replace", label: t("bulkReplace.nav") },
        { key: "noteReview", to: "/edit/notes", label: t("notes.review.nav") },
        { key: "tskReview", to: "/edit/tsk", label: t("tskReview.nav") },
        { key: "speakerReview", to: "/edit/speakers", label: t("speakerReview.nav") },
        { key: "printReview", to: "/edit/print-layouts", label: t("printReview.nav") },
        { key: "lxxReview", to: "/edit/lxx", label: t("lxxReview.nav") },
        { key: "imports", to: "/edit/imports", label: t("imports.nav") },
      );
    }
    items.push(...adminItems);
  }

  return (
    <HeaderMenu
      trigger={<MenuIcon />}
      label={
        account
          ? t("auth.userMenu", { name: account.displayName || account.email })
          : t("nav.settingsMenu")
      }
      heading={account?.email}
      items={items}
      toolbarLabel={t("nav.settings")}
      toolbar={(close) => (
        <>
          <LanguageSwitch role="menuitem" />
          <ThemeToggle role="menuitem" />
          {status === "anonymous" && (
            <Link
              to="/login"
              role="menuitem"
              aria-label={t("auth.signIn")}
              title={t("auth.signIn")}
              className={buttonClasses({ variant: "ghost", size: "sm" })}
              onClick={close}
            >
              <SignInIcon />
            </Link>
          )}
        </>
      )}
      footer={
        account
          ? (close) => (
              <Button
                role="menuitem"
                variant="ghost"
                size="sm"
                className="justify-start"
                onClick={async () => {
                  close();
                  await logout();
                  navigate("/");
                }}
              >
                {t("auth.signOut")}
              </Button>
            )
          : undefined
      }
    />
  );
}

function MenuIcon() {
  return (
    <svg
      aria-hidden="true"
      viewBox="0 0 24 24"
      className={ICON_CLASSES}
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
    >
      <path d="M4 6h16M4 12h16M4 18h16" />
    </svg>
  );
}

function SignInIcon() {
  return (
    <svg
      aria-hidden="true"
      viewBox="0 0 24 24"
      className={ICON_CLASSES}
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
    >
      <path d="M15 3h4a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2h-4" />
      <path d="m10 17 5-5-5-5" />
      <path d="M15 12H3" />
    </svg>
  );
}
