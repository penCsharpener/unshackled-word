import { useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import { NavLink, Outlet, ScrollRestoration, useLocation, useMatches } from "react-router";
import {
  PickerSlotProvider,
  useSetPickerSlot,
  useSetToolsSlot,
  useSetVersionSlot,
} from "@/lib/pickerSlot";
import { SEARCH_ICON_PATHS } from "@/lib/search/icon";
import { setSearchOpen, useSearchState } from "@/lib/search/searchState";
import { useSearchHotkey } from "@/lib/search/useSearchHotkey";
import { Button } from "./Button";
import { HeaderMenu } from "./HeaderMenu";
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
  const setVersionSlot = useSetVersionSlot();
  const setToolsSlot = useSetToolsSlot();
  // A route opts into the app-like layout (page does not scroll, its content fills the height) with
  // `handle: { layout: "fill" }`; below md the page scrolls normally.
  const fill = useMatches().some(
    (match) => (match.handle as { layout?: string } | undefined)?.layout === "fill",
  );
  // `handle: { width: "full" }` drops the max width of header bar, main and footer (padding stays).
  const fullWidth = useMatches().some(
    (match) => (match.handle as { width?: string } | undefined)?.width === "full",
  );
  // `handle: { spacing: "tight" }` keeps the top of main close to the header on a phone (the reader: verse 1 high up).
  const tight = useMatches().some(
    (match) => (match.handle as { spacing?: string } | undefined)?.spacing === "tight",
  );
  const widthClass = fullWidth ? "" : "max-w-page-wide";

  // The search belongs to the reading area: reader, book picker and Strong's page.
  const { pathname } = useLocation();
  const searchAvailable = pathname === "/bible" || pathname.startsWith("/bible/");
  // Shared with the reader: its search chip opens the overlay too.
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
    <div className={`flex min-h-dvh flex-col ${fill ? "md:h-dvh" : ""}`}>
      <header className="app-header sticky top-0 z-30 bg-surface">
        {/* One row at every width: logo menu | book picker (middle) | version menu | search | column switches (from 64rem) | menu. */}
        <div
          className={`mx-auto flex h-full ${widthClass} items-center gap-1 px-2 md:gap-4 md:px-8`}
        >
          <HeaderMenu
            align="start"
            label={t("nav.mainMenu", { name: t("app.name") })}
            triggerTitle={`v${__APP_VERSION__}`}
            triggerClassName="shrink-0 whitespace-nowrap font-scripture text-lg font-semibold text-accent max-md:px-1!"
            trigger={
              <>
                <img src="/logo.svg" alt="" className="h-8 w-auto shrink-0 md:h-9" />
                <span className="hidden whitespace-nowrap md:inline">{t("app.name")}</span>
                <ChevronIcon className="max-md:hidden" />
              </>
            }
            items={[
              { key: "bible", to: "/bible", label: t("nav.bible") },
              { key: "about", to: "/about", label: t("nav.about") },
              { key: "vocab", to: "/vocab", label: t("nav.vocab") },
              { key: "learn", to: "/learn", label: t("nav.learn") },
              { key: "grammar", to: "/grammar", label: t("nav.grammar") },
              { key: "printLayouts", to: "/print-layouts", label: t("nav.printLayouts") },
              { key: "colorLayers", to: "/color-layers", label: t("nav.colorLayers") },
              { key: "colorGroups", to: "/color-groups", label: t("nav.colorGroups") },
            ]}
          />
          {/* The book picker (BookChapterPicker) renders here: in the middle, empty on pages without one. */}
          <div
            ref={setPickerSlot}
            className="flex h-full min-w-0 flex-1 items-center justify-center"
          />
          <div className="flex shrink-0 items-center gap-1 md:gap-2">
            {/* The version menu of the reader (VersionMenu). */}
            <div ref={setVersionSlot} className="flex items-center" />
            {searchAvailable && (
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
            {/* From 64rem the column switches of the reader. */}
            <div ref={setToolsSlot} className="hidden items-center gap-1 lg:flex" />
            <UserMenu />
          </div>
        </div>
      </header>
      <RateLimitNotice />
      <main
        className={`mx-auto flex w-full ${widthClass} flex-1 flex-col px-4 md:px-8 ${
          fill ? "py-4 md:min-h-0 md:pb-2" : tight ? "pt-2 pb-8 md:pt-8" : "py-8"
        }`}
      >
        <Outlet />
      </main>
      <footer className={`mx-auto w-full ${widthClass} px-4 pb-6 text-sm text-fg-muted md:px-8`}>
        <NavLink to={t("nav.privacyPath")} className="hover:text-fg">
          {t("nav.privacy")}
        </NavLink>
      </footer>
      {searchAvailable && <SearchOverlay open={searchOpen} onClose={() => setSearchOpen(false)} />}
      <ScrollRestoration />
    </div>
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

function ChevronIcon({ className = "" }: { className?: string }) {
  return (
    <svg
      aria-hidden="true"
      viewBox="0 0 24 24"
      className={`size-4 shrink-0 text-fg-muted ${className}`}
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
