import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import type { AgentProfile } from "@/lib/agent/types";

export const AI_KEYS_PATH = "/account/ai-keys";

export interface AgentKeyHintProps {
  /** The selected profile; nothing renders without one. */
  profile?: AgentProfile;
}

/**
 * Key state of the selected profile for the caller (roadmap 0032.5f): the reason a profile is
 * unusable, or the note that an Admin without own key runs on the operator key, each with a
 * link to the personal key page.
 */
export function AgentKeyHint({ profile }: AgentKeyHintProps) {
  const { t } = useTranslation();
  if (!profile) return null;
  const operator = profile.usable && profile.keyStatus === "operator";
  if (profile.usable && !operator) return null;
  return (
    <p className="text-sm text-fg-muted">
      {operator ? t("agent.key.operator") : (profile.unusableReason ?? t("agent.dialog.noReason"))}{" "}
      <Link to={AI_KEYS_PATH} className="text-accent underline">
        {t("agent.key.link")}
      </Link>
    </p>
  );
}
