import { QueryClient, QueryObserver } from "@tanstack/react-query";
import { expect, it, vi } from "vitest";
import { refreshReadings, storeReading } from "@/lib/readings/api";
import { storeGoal } from "@/lib/readings/goals";
import type { StudyGoal } from "@/lib/readings/goalTypes";
import type { Reading } from "@/lib/readings/types";
import { dropPicks, refreshLibrary } from "./refresh";

const KEY = ["picker", "goalBooks-1", ""];

it.each<[string, (client: QueryClient) => void]>([
  ["a library change", refreshLibrary],
  ["a saved book or a removed reading", refreshReadings],
  ["a changed reading", (client) => storeReading(client, { id: 1, book: { id: 7 } } as Reading, 1)],
  ["a saved goal", (client) => storeGoal(client, { id: 1 } as StudyGoal, 1)],
])("drops what the pickers offered after %s", (_, write) => {
  const client = new QueryClient();
  client.setQueryData(KEY, []);
  write(client);
  expect(client.getQueryData(KEY)).toBeUndefined();
});

it("leaves the picker on screen alone but marks its entries as old", () => {
  const client = new QueryClient({ defaultOptions: { queries: { staleTime: 300_000 } } });
  client.setQueryData(KEY, []);
  const queryFn = vi.fn(async () => []);
  const stop = new QueryObserver(client, { queryKey: KEY, queryFn }).subscribe(() => {});
  dropPicks(client);
  expect(client.getQueryData(KEY)).toEqual([]);
  expect(client.getQueryState(KEY)?.isInvalidated).toBe(true);
  expect(queryFn).not.toHaveBeenCalled();
  stop();
});
