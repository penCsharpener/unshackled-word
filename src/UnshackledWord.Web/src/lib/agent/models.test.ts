import { beforeEach, describe, expect, it } from "vitest";
import i18n from "@/i18n";
import { profiles } from "@/test/agentFixtures";
import { accountModelsHint, DEFAULT_MODEL, modelOptions } from "./models";

beforeEach(() => i18n.changeLanguage("en"));

const t = i18n.t.bind(i18n);
const [ollama] = profiles;
if (!ollama) throw new Error("fixture missing");

describe("modelOptions", () => {
  it("lists curated models without groups while the account has no further models", () => {
    const options = modelOptions(ollama, t);
    expect(options.map((o) => o.value)).toEqual([DEFAULT_MODEL, "deepseek-v4.1-flash"]);
    expect(options.every((o) => o.group === undefined)).toBe(true);
    expect(accountModelsHint(ollama, t, "en")).toBeNull();
  });

  it("adds the account's models as a second group after the curated ones", () => {
    const profile = {
      ...ollama,
      accountModels: ["qwen9:32b"],
      accountModelsCheckedAt: "2026-11-29T09:00:00Z",
    };
    const options = modelOptions(profile, t);
    expect(options.map((o) => [o.value, o.group])).toEqual([
      [DEFAULT_MODEL, "Curated"],
      ["deepseek-v4.1-flash", "Curated"],
      ["qwen9:32b", "From your account"],
    ]);
    expect(options.at(-1)?.label).toBe("qwen9:32b · price unknown · profile limits");
    expect(accountModelsHint(profile, t, "en")).toBe(
      `List from ${new Date("2026-11-29T09:00:00Z").toLocaleDateString("en")}, Test refreshes it`,
    );
  });
});
