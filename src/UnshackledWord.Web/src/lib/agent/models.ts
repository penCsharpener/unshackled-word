import type { TFunction } from "i18next";
import type { SelectOption } from "@/components/Select";
import type { AgentProfile } from "./types";

/** Select value of the profile's default model: no `model` goes into the request. */
export const DEFAULT_MODEL = "";

/**
 * Options of the model `Select`: the profile default first ("Standard", value empty), then the other curated models;
 * a model with price 0 is marked "im Abo" (flat rate). With account models (roadmap 0032.7f, own key only) the curated
 * models form the group "Kuratiert" and the account's further models follow in "Aus deinem Konto" ("Preis unbekannt ·
 * Profil-Limits").
 */
export function modelOptions(profile: AgentProfile | undefined, t: TFunction): SelectOption[] {
  if (!profile) return [];
  const flat = (m: AgentProfile["models"][number]) =>
    m.inputPricePerMillion === 0 && m.outputPricePerMillion === 0
      ? ` · ${t("agent.dialog.modelFlatRate")}`
      : "";
  const [first, ...rest] = profile.models;
  const defaultTag = first?.tag ?? profile.model;
  const account = profile.accountModels ?? [];
  const curatedGroup = account.length > 0 ? t("agent.dialog.modelCurated") : undefined;
  const accountGroup = t("agent.dialog.modelAccount");
  return [
    {
      value: DEFAULT_MODEL,
      label: `${t("agent.dialog.modelDefault")} · ${defaultTag}${first ? flat(first) : ""}`,
      group: curatedGroup,
    },
    ...rest.map((m) => ({ value: m.tag, label: `${m.tag}${flat(m)}`, group: curatedGroup })),
    ...account.map((tag) => ({
      value: tag,
      label: `${tag} · ${t("agent.dialog.modelAccountNote")}`,
      group: accountGroup,
    })),
  ];
}

/** "Liste vom {date}, Testen aktualisiert" below the model `Select` when the caller's account list was read; else null. */
export function accountModelsHint(
  profile: AgentProfile | undefined,
  t: TFunction,
  language: string,
) {
  if (!profile?.accountModelsCheckedAt) return null;
  return t("agent.dialog.modelAccountList", {
    date: new Date(profile.accountModelsCheckedAt).toLocaleDateString(language),
  });
}
