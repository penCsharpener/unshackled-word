import { describe, expect, it } from "vitest";
import { de } from "@/i18n/de";
import { en } from "@/i18n/en";
import { MAINTAINER_GROUPS, NAV_ITEMS, OVERVIEW_GROUPS } from "./navItems";

const lookup = (source: unknown, path: string) =>
  path
    .split(".")
    .reduce<unknown>((node, key) => (node as Record<string, unknown> | undefined)?.[key], source);

describe("NAV_ITEMS", () => {
  it("has unique keys and addresses", () => {
    expect(new Set(NAV_ITEMS.map((item) => item.key)).size).toBe(NAV_ITEMS.length);
    expect(new Set(NAV_ITEMS.map((item) => item.to)).size).toBe(NAV_ITEMS.length);
  });

  it("gives every page but the dashboard itself a card in a group that a tab shows", () => {
    const shown = [...OVERVIEW_GROUPS, ...MAINTAINER_GROUPS];
    const missing = NAV_ITEMS.filter((item) => !item.card || !shown.includes(item.card.group));
    expect(missing.map((item) => item.key)).toEqual(["bible"]);
  });

  it.each([
    ["de", de],
    ["en", en],
  ])("has a label and a description for every card in %s", (_, texts) => {
    for (const item of NAV_ITEMS) {
      expect(lookup(texts, item.label), item.label).toEqual(expect.any(String));
      if (item.card) {
        expect(lookup(texts, `dashboard.items.${item.key}`), item.key).toEqual(expect.any(String));
      }
    }
  });
});
