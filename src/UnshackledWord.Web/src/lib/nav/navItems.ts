import type { Me } from "@/lib/auth/api";
import { hasWriteRole, isAdmin } from "@/lib/auth/roles";

/** Where the header shows an entry: behind the logo, in the menu at the right, or in its section "Administration". */
export type NavPlace = "logo" | "user" | "admin";

/** Who sees an entry. `anonymous` is for visitors without a session only. */
export type NavAudience = "everyone" | "anonymous" | "signedIn" | "writer" | "admin";

export type NavGroupKey =
  "study" | "join" | "mine" | "account" | "review" | "edit" | "data" | "admin";

export interface NavItem {
  /** Unique; also the key of the description, `dashboard.items.<key>`. */
  key: string;
  to: string;
  /** i18n key of the label, the same in the header and on the dashboard. */
  label: string;
  audience: NavAudience;
  /** Missing: not an entry of the header menus. */
  place?: NavPlace;
  /** Missing: no card on the dashboard. `order` sorts the cards of a group, independent of the header. */
  card?: { group: NavGroupKey; order: number };
}

/**
 * Every page the header menus and the dashboard link to. The array order is the order in the header; a new page is added
 * here once and appears in both.
 */
export const NAV_ITEMS: readonly NavItem[] = [
  { key: "bible", to: "/bible", label: "nav.bible", audience: "everyone", place: "logo" },
  {
    key: "about",
    to: "/about",
    label: "nav.about",
    audience: "everyone",
    place: "logo",
    card: { group: "study", order: 7 },
  },
  {
    key: "vocab",
    to: "/vocab",
    label: "nav.vocab",
    audience: "everyone",
    place: "logo",
    card: { group: "study", order: 1 },
  },
  {
    key: "learn",
    to: "/learn",
    label: "nav.learn",
    audience: "everyone",
    place: "logo",
    card: { group: "study", order: 2 },
  },
  {
    key: "grammar",
    to: "/grammar",
    label: "nav.grammar",
    audience: "everyone",
    place: "logo",
    card: { group: "study", order: 3 },
  },
  {
    key: "printLayouts",
    to: "/print-layouts",
    label: "nav.printLayouts",
    audience: "everyone",
    place: "logo",
    card: { group: "study", order: 4 },
  },
  {
    key: "colorLayers",
    to: "/color-layers",
    label: "nav.colorLayers",
    audience: "everyone",
    place: "logo",
    card: { group: "study", order: 5 },
  },
  {
    key: "colorGroups",
    to: "/color-groups",
    label: "nav.colorGroups",
    audience: "everyone",
    place: "logo",
    card: { group: "study", order: 6 },
  },
  {
    // The header has an icon in its toolbar instead of an entry.
    key: "signIn",
    to: "/login",
    label: "auth.signIn",
    audience: "anonymous",
    card: { group: "join", order: 1 },
  },
  {
    key: "reading",
    to: "/reading",
    label: "reading.overview.nav",
    audience: "signedIn",
    place: "user",
    card: { group: "mine", order: 1 },
  },
  {
    key: "notes",
    to: "/notes",
    label: "notes.mine.nav",
    audience: "signedIn",
    place: "user",
    card: { group: "mine", order: 2 },
  },
  {
    key: "books",
    to: "/books",
    label: "nav.books",
    audience: "signedIn",
    place: "user",
    card: { group: "mine", order: 3 },
  },
  {
    key: "passkeys",
    to: "/account/passkeys",
    label: "auth.passkeys.title",
    audience: "signedIn",
    place: "user",
    card: { group: "account", order: 1 },
  },
  {
    key: "password",
    to: "/account/password",
    label: "auth.changePassword.title",
    audience: "signedIn",
    place: "user",
    card: { group: "account", order: 2 },
  },
  {
    key: "aiKeys",
    to: "/account/ai-keys",
    label: "account.aiKeys.title",
    audience: "writer",
    place: "user",
    card: { group: "account", order: 3 },
  },
  {
    key: "lemmas",
    to: "/edit/lemmas",
    label: "lemmas.menu",
    audience: "signedIn",
    place: "user",
    card: { group: "mine", order: 4 },
  },
  {
    key: "vocabEditor",
    to: "/edit/vocab",
    label: "vocab.editor.nav",
    audience: "writer",
    place: "user",
    card: { group: "edit", order: 1 },
  },
  {
    key: "quality",
    to: "/edit/quality",
    label: "quality.nav",
    audience: "writer",
    place: "user",
    card: { group: "data", order: 1 },
  },
  {
    key: "maintainer",
    to: "/edit/maintainer",
    label: "maintainer.nav",
    audience: "writer",
    place: "user",
    card: { group: "data", order: 2 },
  },
  {
    key: "proposals",
    to: "/edit/proposals",
    label: "agent.proposals.nav",
    audience: "writer",
    place: "user",
    card: { group: "review", order: 1 },
  },
  {
    key: "replace",
    to: "/edit/revision/replace",
    label: "bulkReplace.nav",
    audience: "writer",
    place: "user",
    card: { group: "edit", order: 2 },
  },
  {
    key: "editLibrary",
    to: "/edit/library",
    label: "library.manage.nav",
    audience: "writer",
    place: "user",
    card: { group: "edit", order: 3 },
  },
  {
    key: "noteReview",
    to: "/edit/notes",
    label: "notes.review.nav",
    audience: "writer",
    place: "user",
    card: { group: "review", order: 3 },
  },
  {
    key: "tskReview",
    to: "/edit/tsk",
    label: "tskReview.nav",
    audience: "writer",
    place: "user",
    card: { group: "review", order: 5 },
  },
  {
    key: "speakerReview",
    to: "/edit/speakers",
    label: "speakerReview.nav",
    audience: "writer",
    place: "user",
    card: { group: "review", order: 4 },
  },
  {
    key: "printReview",
    to: "/edit/print-layouts",
    label: "printReview.nav",
    audience: "writer",
    place: "user",
    card: { group: "review", order: 6 },
  },
  {
    key: "lxxReview",
    to: "/edit/lxx",
    label: "lxxReview.nav",
    audience: "writer",
    place: "user",
    card: { group: "review", order: 2 },
  },
  {
    key: "imports",
    to: "/edit/imports",
    label: "imports.nav",
    audience: "writer",
    place: "user",
    card: { group: "data", order: 3 },
  },
  {
    key: "setup",
    to: "/edit/setup",
    label: "admin.setup.menu",
    audience: "admin",
    place: "admin",
    card: { group: "admin", order: 6 },
  },
  {
    key: "users",
    to: "/admin/users",
    label: "admin.users.menu",
    audience: "admin",
    place: "admin",
    card: { group: "admin", order: 1 },
  },
  {
    key: "newUser",
    to: "/admin/users/new",
    label: "admin.users.create",
    audience: "admin",
    place: "admin",
    card: { group: "admin", order: 2 },
  },
  {
    key: "invitations",
    to: "/admin/invitations",
    label: "admin.invitations.menu",
    audience: "admin",
    place: "admin",
    card: { group: "admin", order: 3 },
  },
  {
    key: "adminLog",
    to: "/admin/log",
    label: "admin.log.menu",
    audience: "admin",
    place: "admin",
    card: { group: "admin", order: 4 },
  },
  {
    key: "settings",
    to: "/admin/settings",
    label: "admin.settings.menu",
    audience: "admin",
    place: "admin",
    card: { group: "admin", order: 5 },
  },
];

/** Link groups of the dashboard tabs, in the order of the page; a group without a visible entry is left out. */
export const OVERVIEW_GROUPS: readonly NavGroupKey[] = ["mine", "study", "account", "join"];
export const MAINTAINER_GROUPS: readonly NavGroupKey[] = ["review", "edit", "data", "admin"];

function isVisible(item: NavItem, user: Me | null): boolean {
  switch (item.audience) {
    case "everyone":
      return true;
    case "anonymous":
      return !user;
    case "signedIn":
      return !!user;
    case "writer":
      return hasWriteRole(user);
    case "admin":
      return isAdmin(user);
  }
}

/** Entries of one header menu that `user` (null: no session) sees, in header order. */
export const headerItems = (place: NavPlace, user: Me | null): NavItem[] =>
  NAV_ITEMS.filter((item) => item.place === place && isVisible(item, user));

export interface NavGroup {
  key: NavGroupKey;
  items: NavItem[];
}

/** The given dashboard groups with the entries `user` (null: no session) sees, without empty groups. */
export const cardGroups = (keys: readonly NavGroupKey[], user: Me | null): NavGroup[] =>
  keys
    .map((key) => ({
      key,
      items: NAV_ITEMS.filter((item) => item.card?.group === key && isVisible(item, user)).sort(
        (a, b) => (a.card?.order ?? 0) - (b.card?.order ?? 0),
      ),
    }))
    .filter((group) => group.items.length > 0);
