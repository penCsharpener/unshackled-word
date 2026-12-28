import { ApiError, api } from "@/lib/api";
import type {
  ColorChapter,
  ColorLayer,
  ColorOccurrence,
  ColorRulePreview,
  ColorRulePreviewRequest,
  ColorSpanPage,
  ColorStyleTags,
  ColorStyleUsage,
  CreateColorSpanRequest,
  SaveColorRuleRequest,
  SaveColorStyleRequest,
} from "./types";

const BASE = "/colorLayers";

/** React Query keys. The answers depend on who is signed in. */
export const colorLayerKeys = {
  all: ["colorLayers"] as const,
  list: (userId: number | null) => ["colorLayers", "list", userId] as const,
  detail: (id: number, userId: number | null) => ["colorLayers", "detail", id, userId] as const,
  spans: ["colorLayers", "spans"] as const,
  spanPage: (id: number, userId: number | null, page: number, level: number) =>
    ["colorLayers", "spans", id, userId, page, level] as const,
  previews: ["colorLayers", "preview"] as const,
  preview: (userId: number | null, body: ColorRulePreviewRequest) =>
    ["colorLayers", "preview", userId, body] as const,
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
  spans: (id: number, page: number, level: number, signal?: AbortSignal) =>
    api.get<ColorSpanPage>(`${BASE}/${id}/spans?page=${page}&level=${level}`, signal),
  create: (body: { name: string; description?: string; cc0: boolean }) =>
    api.post<ColorLayer>(BASE, body),
  update: (id: number, body: { name: string; description?: string }) =>
    api.put<ColorLayer>(`${BASE}/${id}`, body),
  remove: (id: number) => api.delete<void>(`${BASE}/${id}`),
  createStyle: (id: number, body: SaveColorStyleRequest) =>
    api.post<ColorLayer>(`${BASE}/${id}/styles`, body),
  updateStyle: (id: number, styleId: number, body: SaveColorStyleRequest) =>
    api.put<ColorLayer>(`${BASE}/${id}/styles/${styleId}`, body),
  /** The writes on tags answer the chapter as it then is, at `level`. */
  createSpan: (id: number, body: CreateColorSpanRequest) =>
    api.post<ColorChapter>(`${BASE}/${id}/spans`, body),
  updateSpan: (id: number, spanId: number, body: { styleId: number; level: number }) =>
    api.put<ColorChapter>(`${BASE}/${id}/spans/${spanId}`, body),
  removeSpan: (id: number, spanId: number, level: number) =>
    api.delete<ColorChapter>(`${BASE}/${id}/spans/${spanId}?level=${level}`),
  /** The writes on rules and exceptions answer the layer. */
  createRule: (id: number, body: SaveColorRuleRequest) =>
    api.post<ColorLayer>(`${BASE}/${id}/bulkTags`, body),
  updateRule: (id: number, ruleId: number, body: SaveColorRuleRequest) =>
    api.put<ColorLayer>(`${BASE}/${id}/bulkTags/${ruleId}`, body),
  removeRule: (id: number, ruleId: number) =>
    api.delete<ColorLayer>(`${BASE}/${id}/bulkTags/${ruleId}`),
  addException: (id: number, ruleId: number, at: ColorOccurrence) =>
    api.put<ColorLayer>(`${BASE}/${id}/bulkTags/${ruleId}/exceptions`, at),
  removeException: (id: number, ruleId: number, at: ColorOccurrence) =>
    api.delete<ColorLayer>(
      `${BASE}/${id}/bulkTags/${ruleId}/exceptions?lxxRefId=${at.lxxRefId}&position=${at.position}&occurrence=${at.occurrence}`,
    ),
  /** The occurrences of a rule that colour the shown German word. */
  ruleWord: (
    id: number,
    ruleId: number,
    at: { bibleBookId: number; chapter: number; level: number; verse: number; position: number },
  ) =>
    api.get<{ occurrences: ColorOccurrence[] }>(
      `${BASE}/${id}/bulkTags/${ruleId}/word?bibleBookId=${at.bibleBookId}&chapter=${at.chapter}&level=${at.level}&verse=${at.verse}&position=${at.position}`,
    ),
  previewRule: (body: ColorRulePreviewRequest, signal?: AbortSignal) =>
    api.post<ColorRulePreview>(`${BASE}/bulkTags/preview`, body, signal),
  /** Maintainers only: picks the layer for the seed export, or takes it out. */
  setInSeed: (id: number, inSeed: boolean) =>
    api.put<ColorLayer>(`/maintainer${BASE}/${id}/seed`, { inSeed }),
  /** Maintainers only: hiding needs a reason; both go to the admin log. */
  setHidden: (id: number, hidden: boolean, reason?: string) =>
    api.put<ColorLayer>(`/maintainer${BASE}/${id}/hidden`, { hidden, reason }),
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
