import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import i18n from "@/i18n";
import { AuthProvider } from "@/lib/auth/AuthContext";
import { ThemeProvider } from "@/lib/theme";
import { json, me, stubApi } from "@/test/authHelpers";
import { AppShell } from "./AppShell";

/** Entries of both header menus, pinned per role: section headings and links in the order of the page. */
const LOGO = [
  "Bibel /bible",
  "Über /about",
  "Vokabeln /vocab",
  "Lernen /learn",
  "Grammatik /grammar",
  "Druckausgaben /print-layouts",
  "Farbebenen /color-layers",
  "Wortgruppen /color-groups",
];
const OWN = [
  "Lesefortschritt /reading",
  "Meine Notizen /notes",
  "Bücher /books",
  "Passkeys /account/passkeys",
  "Passwort ändern /account/password",
];
const LEMMAS = "Lemmata bearbeiten /edit/lemmas";
const WRITER = [
  ...OWN,
  "KI-Schlüssel /account/ai-keys",
  LEMMAS,
  "Vokabeln bearbeiten /edit/vocab",
  "Datenqualität /edit/quality",
  "Wartung /edit/maintainer",
  "KI-Vorschläge /edit/proposals",
  "Stapel-Ersetzung /edit/revision/replace",
  "Bibliothek pflegen /edit/library",
  "Notizen prüfen /edit/notes",
  "TSK-Vorschläge /edit/tsk",
  "Sprecher prüfen /edit/speakers",
  "Druckvorschläge /edit/print-layouts",
  "LXX prüfen /edit/lxx",
  "Import/Export Daten /edit/imports",
];
const ADMIN = [
  "# Administration",
  "Ersteinrichtung /edit/setup",
  "Benutzer /admin/users",
  "Benutzer anlegen /admin/users/new",
  "Einladungen /admin/invitations",
  "Admin-Protokoll /admin/log",
  "Einstellungen /admin/settings",
];

beforeEach(async () => {
  vi.stubGlobal("matchMedia", () => ({
    matches: false,
    addEventListener: () => {},
    removeEventListener: () => {},
  }));
  vi.stubGlobal("scrollTo", () => {});
  await i18n.changeLanguage("de");
});
afterEach(() => vi.unstubAllGlobals());

function renderShell(roles: string[] | null) {
  stubApi({
    "GET /auth/me": () => (roles ? json({ ...me, roles }) : new Response("", { status: 401 })),
  });
  const router = createMemoryRouter([{ path: "/", element: <AppShell /> }]);
  render(
    <QueryClientProvider client={new QueryClient()}>
      <ThemeProvider>
        <AuthProvider>
          <RouterProvider router={router} />
        </AuthProvider>
      </ThemeProvider>
    </QueryClientProvider>,
  );
}

/** "# heading" for a section, "label address" for a link; the toolbar and the sign-out button are left out. */
function entries(menu: HTMLElement): string[] {
  return [...menu.querySelectorAll('[role="presentation"], a[role="menuitem"]')]
    .filter((element) => !element.closest('[role="group"]'))
    .map((element) =>
      element.tagName === "A"
        ? `${element.textContent} ${element.getAttribute("href")}`
        : `# ${element.textContent}`,
    );
}

describe("entries of the header menus", () => {
  it.each([
    ["an anonymous visitor", null, []],
    ["a plain user", ["user"], [...OWN, LEMMAS]],
    ["a maintainer", ["user", "maintainer"], WRITER],
    ["an admin", ["user", "admin"], [...WRITER, ...ADMIN]],
  ])("are the same as ever for %s", async (_, roles, expected) => {
    renderShell(roles);
    const trigger = await screen.findByRole("button", { name: roles ? /Ada/ : "Menü" });
    await userEvent.click(trigger);
    if (!roles) await screen.findByRole("menuitem", { name: "Anmelden" });
    expect(entries(screen.getByRole("menu"))).toEqual(expected);
    if (roles) {
      const items = within(screen.getByRole("menu")).getAllByRole("menuitem");
      expect(items.at(-1)).toHaveTextContent("Abmelden");
    }

    await userEvent.click(screen.getByRole("button", { name: /Navigation/ }));
    expect(entries(screen.getByRole("menu"))).toEqual(LOGO);
  });
});
