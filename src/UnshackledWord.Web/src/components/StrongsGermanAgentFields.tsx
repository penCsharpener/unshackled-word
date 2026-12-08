import { useEffect } from "react";
import { useTranslation } from "react-i18next";
import { type AgentChoiceStore, useAgentChoiceOf } from "@/lib/agent/choiceStore";
import { accountModelsHint, DEFAULT_MODEL, modelOptions } from "@/lib/agent/models";
import { useAgentProfiles } from "@/lib/agent/queries";
import { strongsGermanAgentChoice } from "@/lib/strongsGerman/agentChoice";
import { AgentKeyHint } from "./AgentKeyHint";
import { FormError } from "./FormError";
import { Select } from "./Select";

/**
 * Profile and model of the German Strong's translation (roadmap 0036.3), the same selects as the agent run cards, but the
 * choice is shared by the Strong's page and the bulk run card and remembered in this browser (`lib/strongsGerman/agentChoice`).
 * Falls back to the first usable profile when the remembered one is gone or unusable. Prop `store` picks another remembered choice
 * (the LXX bulk tagging tab passes its own, `lib/lxxBulk/queue`).
 */
export function StrongsGermanAgentFields({
  disabled = false,
  store = strongsGermanAgentChoice,
}: {
  disabled?: boolean;
  store?: AgentChoiceStore;
}) {
  const { t, i18n } = useTranslation();
  const choice = useAgentChoiceOf(store);
  const setAgentChoice = store.set;
  const profiles = useAgentProfiles();
  const list = profiles.data;
  const selected = list?.find((p) => p.name === choice.profile);

  useEffect(() => {
    if (!list) return;
    const usable = list.find((p) => p.name === choice.profile && p.usable);
    if (usable) return;
    const first = list.find((p) => p.usable)?.name;
    setAgentChoice({ profile: first, model: DEFAULT_MODEL });
  }, [list, choice.profile, setAgentChoice]);

  const profileList = list ?? [];
  const modelHint = accountModelsHint(selected, t, i18n.language);

  return (
    <div className="flex flex-wrap items-end gap-3">
      <Select
        label={t("agent.dialog.profile")}
        value={choice.profile ?? ""}
        onChange={(value) => setAgentChoice({ profile: value, model: DEFAULT_MODEL })}
        disabled={profileList.length === 0 || disabled}
        options={profileList.map((p) => ({
          value: p.name,
          label: p.usable
            ? `${p.name} · ${p.model}`
            : `${p.name} · ${t("agent.dialog.unusable", { reason: p.unusableReason ?? t("agent.dialog.noReason") })}`,
          disabled: !p.usable,
          title: p.unusableReason,
        }))}
      />
      <AgentKeyHint profile={selected ?? profileList[0]} />
      <Select
        label={t("agent.dialog.model")}
        value={choice.model}
        onChange={(model) => setAgentChoice({ profile: choice.profile, model })}
        disabled={!selected?.usable || disabled}
        options={modelOptions(selected, t)}
      />
      {modelHint ? <p className="text-xs text-fg-muted">{modelHint}</p> : null}
      {profiles.isError ? <FormError message={t("agent.dialog.profilesFailed")} /> : null}
      {profiles.isSuccess && !profileList.some((p) => p.usable) ? (
        <FormError message={t("agent.dialog.noUsableProfile")} />
      ) : null}
    </div>
  );
}
