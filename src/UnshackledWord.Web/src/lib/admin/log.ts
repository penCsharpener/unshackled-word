import { api } from "@/lib/api";

/** Actions written to the admin log; mirrors `Application.Features.UserAdmin.AdminActions.All` (roadmap 0020, 05-api.md; note review actions from roadmap 0023.5, TSK suggestion actions from 0024.6, AI key actions from 0032.2, setting changes from migration 0066, printed editions from 0040.8 and 0040.12). */
export const ADMIN_ACTIONS = [
  "user_created",
  "user_updated",
  "role_granted",
  "role_revoked",
  "user_deactivated",
  "user_reactivated",
  "password_reset_sent",
  "welcome_sent",
  "invite_created",
  "invite_revoked",
  "invite_emailed",
  "note_approved",
  "note_rejected",
  "note_hidden",
  "note_unhidden",
  "tsk_proposal_accepted",
  "tsk_proposal_rejected",
  "ai_key_set",
  "ai_key_removed",
  "ai_keys_rewrapped",
  "app_setting_changed",
  "lemma_form_added",
  "lemma_form_updated",
  "lemma_form_removed",
  "print_layout_created",
  "print_layout_updated",
  "print_layout_deleted",
  "print_layout_accepted",
  "print_layout_rejected",
  "print_layout_proposal_accepted",
  "print_layout_proposal_rejected",
  "color_layer_hidden",
  "color_layer_unhidden",
  "library_entry_updated",
  "library_entry_deleted",
  "library_entry_merged",
  "library_imported",
] as const;

export type AdminAction = (typeof ADMIN_ACTIONS)[number];

/** Mirrors `Domain.WebApi.UserAdmin.AdminLogItem`; nulls are omitted by the API. */
export interface AdminLogItem {
  id: number;
  createdAt: string;
  action: string;
  actorUserId: number;
  actorDisplayName: string;
  targetUserId?: number | null;
  targetDisplayName?: string | null;
  inviteCodeId?: number | null;
  details?: unknown;
}

export interface AdminLogResponse {
  items: AdminLogItem[];
  total: number;
  page: number;
  pageSize: number;
}

export interface AdminLogQuery {
  userId?: number;
  action?: string;
  page: number;
  pageSize?: number;
}

export const ADMIN_LOG_PAGE_SIZE = 50;

export function adminLogQueryString(query: AdminLogQuery): string {
  const params = new URLSearchParams();
  if (query.userId !== undefined) params.set("userId", String(query.userId));
  if (query.action) params.set("action", query.action);
  params.set("page", String(query.page));
  params.set("pageSize", String(query.pageSize ?? ADMIN_LOG_PAGE_SIZE));
  return params.toString();
}

/** Typed wrapper for `/api/admin/log` (admin role required). */
export const adminLogApi = {
  list: (query: AdminLogQuery, signal?: AbortSignal) =>
    api.get<AdminLogResponse>(`/admin/log?${adminLogQueryString(query)}`, signal),
};

/** A positive integer from a query-string value, or undefined for anything else. */
export function parseUserId(value: string | null): number | undefined {
  if (!value || !/^\d+$/.test(value)) return undefined;
  const id = Number(value);
  return id > 0 ? id : undefined;
}

/** One line of `key: value` pairs for the log's details (the shape depends on the action); "" when empty. */
export function detailsSummary(details: unknown): string {
  if (details === null || details === undefined) return "";
  if (typeof details === "string") return details;
  if (typeof details === "number" || typeof details === "boolean") return String(details);
  if (Array.isArray(details)) {
    return details
      .map((value) => detailsSummary(value))
      .filter(Boolean)
      .join(", ");
  }
  if (typeof details === "object") {
    return Object.entries(details)
      .map(([key, value]) => [key, detailsSummary(value)] as const)
      .filter(([, value]) => value !== "")
      .map(([key, value]) => `${key}: ${value}`)
      .join("; ");
  }
  return "";
}

/**
 * The details of one log entry as a line. Printed editions and library entries carry their whole state `before` and `after` a change: only the
 * changed fields are listed as "old → new", a new, deleted or merged one with its fields.
 */
export function logDetails(item: Pick<AdminLogItem, "action" | "details">): string {
  const { details } = item;
  if (item.action === "library_imported" && isRecord(details)) {
    // the ids are there to take an import back by hand; thousands of them do not belong in a table cell
    const { bookIds, authorIds, publisherIds, ...counts } = details;
    return detailsSummary(counts);
  }
  if (!/^(print_layout|library_entry)_/.test(item.action) || !isRecord(details))
    return detailsSummary(details);
  const { before, after, ...rest } = details;
  if (!isRecord(before) || !isRecord(after)) {
    return detailsSummary({
      ...rest,
      ...(isRecord(before) ? before : {}),
      ...(isRecord(after) ? after : {}),
    });
  }
  const changes = [...new Set([...Object.keys(before), ...Object.keys(after)])]
    .map((key) => [key, detailsSummary(before[key]), detailsSummary(after[key])])
    .filter(([, from, to]) => from !== to)
    .map(([key, from, to]) => `${key}: ${from || "–"} → ${to || "–"}`);
  return [detailsSummary(rest), ...changes].filter(Boolean).join("; ");
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}
