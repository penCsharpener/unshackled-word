import { describe, expect, it } from "vitest";
import { contrast, tokens } from "./contrast";

describe.each([
  ["light", ':root,\n[data-theme="light"]'],
  ["dark", ':root[data-theme="dark"]'],
])("map colours, %s", (_, selector) => {
  const theme = tokens(selector);
  const token = (name: string) => theme.get(name) as number[];

  it.each(["map-land", "map-water"])("keeps names readable and pins visible on %s", (ground) => {
    expect(contrast(token("fg"), token(ground))).toBeGreaterThanOrEqual(4.5);
    expect(contrast(token("accent"), token(ground))).toBeGreaterThanOrEqual(3);
  });
});
