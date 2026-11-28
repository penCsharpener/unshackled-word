import type { TFunction } from "i18next";
import type { AgentProfile } from "./types";

/** Select value of the profile's default model: no `model` goes into the request. */
export const DEFAULT_MODEL = "";

/**
 * Options of the model `Select`: the profile default first ("Standard", value empty), then the other curated models;
 * a model with price 0 is marked "im Abo" (flat rate).
 */
export function modelOptions(profile: AgentProfile | undefined, t: TFunction) {
  if (!profile) return [];
  const flat = (m: AgentProfile["models"][number]) =>
    m.inputPricePerMillion === 0 && m.outputPricePerMillion === 0
      ? ` · ${t("agent.dialog.modelFlatRate")}`
      : "";
  const [first, ...rest] = profile.models;
  const defaultTag = first?.tag ?? profile.model;
  return [
    {
      value: DEFAULT_MODEL,
      label: `${t("agent.dialog.modelDefault")} · ${defaultTag}${first ? flat(first) : ""}`,
    },
    ...rest.map((m) => ({ value: m.tag, label: `${m.tag}${flat(m)}` })),
  ];
}
