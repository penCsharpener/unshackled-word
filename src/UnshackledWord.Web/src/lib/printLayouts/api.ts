import { ApiError, api } from "@/lib/api";
import type {
  PrintColumns,
  PrintLayout,
  PrintLayoutProblem,
  SavePrintLayoutRequest,
} from "./types";

const BASE = "/printLayouts";

/** React Query keys; everything under `all` is refreshed after a write. The answers depend on who is signed in. */
export const printLayoutKeys = {
  all: ["printLayouts"] as const,
  list: (userId: number | null) => ["printLayouts", "list", userId] as const,
  detail: (id: number, userId: number | null) => ["printLayouts", "detail", id, userId] as const,
  columns: (id: number, userId: number | null) => ["printLayouts", "columns", id, userId] as const,
};

export const printLayoutApi = {
  list: async (signal?: AbortSignal) =>
    (await api.get<{ printLayouts: PrintLayout[] }>(BASE, signal)).printLayouts,
  get: (id: number, signal?: AbortSignal) => api.get<PrintLayout>(`${BASE}/${id}`, signal),
  columns: (id: number, signal?: AbortSignal) =>
    api.get<PrintColumns>(`${BASE}/${id}/columns`, signal),
  create: (body: SavePrintLayoutRequest) => api.post<PrintLayout>(BASE, body),
  update: (id: number, body: SavePrintLayoutRequest) =>
    api.put<PrintLayout>(`${BASE}/${id}`, { id, ...body }),
  remove: (id: number) => api.delete<void>(`${BASE}/${id}`),
};

/** The `PrintLayoutProblem` of a refused call, else undefined. */
export function printLayoutProblem(error: unknown): PrintLayoutProblem | undefined {
  if (!(error instanceof ApiError) || !error.body) return undefined;
  try {
    const body = JSON.parse(error.body) as Partial<PrintLayoutProblem>;
    return typeof body.code === "string" ? (body as PrintLayoutProblem) : undefined;
  } catch {
    return undefined;
  }
}
