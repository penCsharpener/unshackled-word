import { useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api";

/** A word group (roadmap 0045): Strong's numbers any colour rule can use; only maintainers change it. */
export interface ColorGroup {
  id: number;
  name: string;
  description?: string;
  keyCount: number;
  /** Rules that use it; it cannot be deleted while there are any. */
  ruleCount: number;
  /** Only in the answer about one group. */
  keys?: string[];
  /** The layers whose rules use it, without hidden ones. Only in the answer about one group. */
  layers?: { id: number; name: string; ruleCount: number }[];
}

export interface SaveColorGroupRequest {
  name: string;
  description?: string;
  keys: string[];
}

const BASE = "/colorGroups";

export const colorGroupKeys = {
  all: ["colorGroups"] as const,
  list: ["colorGroups", "list"] as const,
  detail: (id: number) => ["colorGroups", "detail", id] as const,
};

export const colorGroupApi = {
  list: async (signal?: AbortSignal) =>
    (await api.get<{ groups: ColorGroup[] }>(BASE, signal)).groups,
  get: (id: number, signal?: AbortSignal) => api.get<ColorGroup>(`${BASE}/${id}`, signal),
  create: (body: SaveColorGroupRequest) => api.post<ColorGroup>(BASE, body),
  update: (id: number, body: SaveColorGroupRequest) => api.put<ColorGroup>(`${BASE}/${id}`, body),
  remove: (id: number) => api.delete<void>(`${BASE}/${id}`),
};

export const useColorGroups = () =>
  useQuery({ queryKey: colorGroupKeys.list, queryFn: ({ signal }) => colorGroupApi.list(signal) });

export const useColorGroup = (id: number, enabled: boolean) =>
  useQuery({
    queryKey: colorGroupKeys.detail(id),
    queryFn: ({ signal }) => colorGroupApi.get(id, signal),
    enabled,
  });
