import { api } from "@/lib/api";

/** A configured token cap of a profile or one of its models; mirrors `Domain.WebApi.Admin.AgentTokenCapDefault`. */
export interface AgentTokenCapDefault {
  profile: string;
  /** Omitted for the profile-level cap. */
  model?: string;
  /** Omitted when the profile sets no cap. */
  maxTokensPerRun?: number;
}

/** Mirrors `Domain.WebApi.Admin.AgentTokenCapResponse`; nulls are omitted by the API. */
export interface AgentTokenCap {
  /** The Admin override; omitted when the profile caps apply. */
  value?: number;
  updatedAt?: string;
  max: number;
  profileDefaults: AgentTokenCapDefault[];
}

/** Typed wrapper for `/api/admin/settings/*` (admin role required). */
export const adminSettingsApi = {
  tokenCap: (signal?: AbortSignal) =>
    api.get<AgentTokenCap>("/admin/settings/agent-token-cap", signal),
  /** `null` removes the override, so the profile caps apply again. */
  setTokenCap: (value: number | null) =>
    api.put<AgentTokenCap>("/admin/settings/agent-token-cap", { value }),
};
