import { useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import { NavLink, Outlet, ScrollRestoration, useLocation, useMatches } from "react-router";
import { HeaderInfoProvider } from "@/lib/headerInfo";
import { PickerSlotProvider, useSetPickerSlot } from "@/lib/pickerSlot";
import { SEARCH_ICON_PATHS } from "@/lib/search/icon";
import { setSearchOpen, useSearchState } from "@/lib/search/searchState";
import { useSearchHotkey } from "@/lib/search/useSearchHotkey";
import { useMediaQuery } from "@/lib/useMediaQuery";
import { Button } from "./Button";
import { HeaderMenu } from "./HeaderMenu";
import { HeaderWordInfo } from "./HeaderWordInfo";
import { RateLimitNotice } from "./RateLimitNotice";
import { SearchOverlay } from "./SearchOverlay";
import { UserMenu } from "./UserMenu";

export function AppShell() {
  return (
    <PickerSlotProvider>
      <AppShellContent />
    </PickerSlotProvider>
  );
}

function AppShellContent() {
  const { t } = useTranslation();
  const setPickerSlot = useSetPickerSlot();
  // A route opts into the app-like layout (page does not scroll, its content fills the height) with
  // `handle: { layout: "fill" }`; below md the page scrolls normally.
  const fill = useMatches().some(
    (match) => (match.handle as { layout?: string } | undefined)?.layout === "fill",
  );
  // `handle: { width: "full" }` drops the max width of header bar, main and footer (padding stays).
  const fullWidth = useMatches().some(
    (match) => (match.handle as { width?: string } | undefined)?.width === "full",
  );
  const widthClass = fullWidth ? "" : "max-w-page-wide";

  // The search belongs to the reading area: reader, book picker and Strong's page.
  const { pathname } = useLocation();
  const searchAvailable = pathname === "/bible" || pathname.startsWith("/bible/");
  // Shared with the reader: its search chip opens the overlay too.
  const wide = useMediaQuery("(min-width: 48rem)");
  const searchOpen = useSearchState().open;
  const searchButton = useRef<HTMLButtonElement>(null);
  const wasOpen = useRef(false);
  useSearchHotkey(searchAvailable && !searchOpen, () => setSearchOpen(true));
  // Closing returns focus to the magnifier (the dialog restores the element focused before it opened).
  useEffect(() => {
    if (wasOpen.current && !searchOpen) searchButton.current?.focus({ preventScroll: true });
    wasOpen.current = searchOpen;
  }, [searchOpen]);

  return (
    <HeaderInfoProvider>
      <div className={`flex min-h-dvh flex-col ${fill ? "md:h-dvh" : ""}`}>
        <header className="app-header sticky top-0 z-30 bg-surface">
          {/* One row at every width: logo menu | search + word info (from md) | chapter picker (from 1200px) | menu. */}
          <div
            className={`mx-auto flex h-full ${widthClass} items-center gap-2 px-4 md:gap-4 md:px-8`}
          >
            <HeaderMenu
              align="start"
              label={t("nav.mainMenu", { name: t("app.name") })}
              triggerTitle={`v${__APP_VERSION__}`}
              triggerClassName="shrink-0 whitespace-nowrap font-scripture text-lg font-semibold text-accent"
              trigger={
                <>
                  <img src="/logo.svg" alt="" className="h-8 w-auto shrink-0 md:h-9" />
                  <span className="hidden whitespace-nowrap md:inline">{t("app.name")}</span>
                  <ChevronIcon />
                </>
              }
              items={[
                { key: "bible", to: "/bible", label: t("nav.bible") },
                { key: "about", to: "/about", label: t("nav.about") },
                { key: "vocab", to: "/vocab", label: t("nav.vocab") },
                { key: "learn", to: "/learn", label: t("nav.learn") },
                { key: "grammar", to: "/grammar", label: t("nav.grammar") },
              ]}
            />
            {/* Centre of the menu from md: search bar next to the word info. Below md the word info is a sticky footer. */}
            <div className="hidden h-full min-w-0 flex-1 items-center gap-4 md:flex">
              {searchAvailable && wide && (
                <Button
                  variant="secondary"
                  size="sm"
                  className="w-48 shrink-0 justify-start gap-2 text-fg-muted lg:w-64"
                  aria-label={t("search.open")}
                  aria-keyshortcuts="f"
                  aria-haspopup="dialog"
                  onClick={() => setSearchOpen(true)}
                >
                  <SearchIcon />
                  <span className="truncate">{t("search.open")}</span>
                </Button>
              )}
              <HeaderWordInfo />
            </div>
            {/* From 1200px the chapter picker (HeaderPickerBar) is rendered here: one slim menu row. */}
            <div ref={setPickerSlot} className="hidden h-full shrink-0 items-center laptop:flex" />
            <div className="ml-auto flex shrink-0 items-center gap-2 md:ml-0">
              {searchAvailable && !wide && (
                <Button
                  ref={searchButton}
                  variant="ghost"
                  size="sm"
                  aria-label={t("search.open")}
                  title={t("search.open")}
                  aria-keyshortcuts="f"
                  aria-haspopup="dialog"
                  onClick={() => setSearchOpen(true)}
                >
                  <SearchIcon />
                </Button>
              )}
              <UserMenu />
            </div>
          </div>
        </header>
        <HeaderWordInfo variant="footer" />
        <RateLimitNotice />
        <main
          className={`mx-auto flex w-full ${widthClass} flex-1 flex-col px-4 md:px-8 ${
            fill ? "py-4 md:min-h-0 md:pb-2" : "py-8"
          }`}
        >
          <Outlet />
        </main>
        <footer className={`mx-auto w-full ${widthClass} px-4 pb-6 text-sm text-fg-muted md:px-8`}>
          <NavLink to={t("nav.privacyPath")} className="hover:text-fg">
            {t("nav.privacy")}
          </NavLink>
        </footer>
        {searchAvailable && (
          <SearchOverlay open={searchOpen} onClose={() => setSearchOpen(false)} />
        )}
        <ScrollRestoration />
      </div>
    </HeaderInfoProvider>
  );
}

function SearchIcon() {
  return (
    <svg
      aria-hidden="true"
      viewBox="0 0 24 24"
      className="size-5 shrink-0"
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
    >
      {SEARCH_ICON_PATHS.map((d) => (
        <path key={d} d={d} />
      ))}
    </svg>
  );
}

function ChevronIcon() {
  return (
    <svg
      aria-hidden="true"
      viewBox="0 0 24 24"
      className="size-4 shrink-0 text-fg-muted"
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
    >
      <path d="m6 9 6 6 6-6" />
    </svg>
  );
}
