import { ApiError, api } from "@/lib/api";
import type {
  ColorChapter,
  ColorLayer,
  ColorStyleTags,
  ColorStyleUsage,
  SaveColorStyleRequest,
} from "./types";

const BASE = "/colorLayers";

/** React Query keys. The answers depend on who is signed in. */
export const colorLayerKeys = {
  all: ["colorLayers"] as const,
  list: (userId: number | null) => ["colorLayers", "list", userId] as const,
  detail: (id: number, userId: number | null) => ["colorLayers", "detail", id, userId] as const,
  chapters: ["colorLayers", "chapter"] as const,
  chapter: (id: number, userId: number | null, bookId: number, chapter: number, level: number) =>
    ["colorLayers", "chapter", id, userId, bookId, chapter, level] as const,
};

export const colorLayerApi = {
  list: async (signal?: AbortSignal) =>
    (await api.get<{ layers: ColorLayer[] }>(BASE, signal)).layers,
  get: (id: number, signal?: AbortSignal) => api.get<ColorLayer>(`${BASE}/${id}`, signal),
  chapter: (id: number, bookId: number, chapter: number, level: number, signal?: AbortSignal) =>
    api.get<ColorChapter>(`${BASE}/${id}/chapter/${bookId}/${chapter}?level=${level}`, signal),
  create: (body: { name: string; description?: string; cc0: boolean }) =>
    api.post<ColorLayer>(BASE, body),
  update: (id: number, body: { name: string; description?: string }) =>
    api.put<ColorLayer>(`${BASE}/${id}`, body),
  remove: (id: number) => api.delete<void>(`${BASE}/${id}`),
  createStyle: (id: number, body: SaveColorStyleRequest) =>
    api.post<ColorLayer>(`${BASE}/${id}/styles`, body),
  updateStyle: (id: number, styleId: number, body: SaveColorStyleRequest) =>
    api.put<ColorLayer>(`${BASE}/${id}/styles/${styleId}`, body),
  /** Without `tags` a style in use is refused, see `styleUsage`. */
  removeStyle: (id: number, styleId: number, tags?: ColorStyleTags) => {
    const query = !tags ? "" : "moveTo" in tags ? `?moveTo=${tags.moveTo}` : "?withTags=true";
    return api.delete<void>(`${BASE}/${id}/styles/${styleId}${query}`);
  },
};

/** The counts of a refused delete, else undefined. */
export function styleUsage(error: unknown): ColorStyleUsage | undefined {
  if (!(error instanceof ApiError) || error.status !== 409) return undefined;
  try {
    const body = JSON.parse(error.body) as Partial<ColorStyleUsage>;
    return { spanCount: body.spanCount ?? 0, bulkTagCount: body.bulkTagCount ?? 0 };
  } catch {
    return undefined;
  }
}
