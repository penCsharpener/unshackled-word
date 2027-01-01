import { QueryClient } from "@tanstack/react-query";
import { afterEach, describe, expect, it, vi } from "vitest";
import { ApiError, api } from "@/lib/api";
import { goalKeys, readingsApi, storeReading } from "./api";
import { mayUse } from "./rules";
import type { Reading } from "./types";

const zone = (name: string) =>
  vi
    .spyOn(Intl.DateTimeFormat.prototype, "resolvedOptions")
    .mockReturnValue({ timeZone: name } as Intl.ResolvedDateTimeFormatOptions);
const refused = (code: string) => new ApiError(400, code, JSON.stringify({ code }));

afterEach(() => vi.restoreAllMocks());

describe("invalidation", () => {
  it("lets the study goals load again after an entry", () => {
    const client = new QueryClient();
    client.setQueryData(goalKeys.list(1), []);
    client.setQueryData(goalKeys.one(2, 1), {});
    storeReading(client, { id: 3, state: "open", book: { id: 7 } } as Reading, 1);
    expect(client.getQueryState(goalKeys.list(1))?.isInvalidated).toBe(true);
    expect(client.getQueryState(goalKeys.one(2, 1))?.isInvalidated).toBe(true);
  });
});

describe("readingsApi", () => {
  it("sends the time zone of the browser with every call", async () => {
    zone("Europe/Berlin");
    const get = vi.spyOn(api, "get").mockResolvedValue({ readings: [] });
    const post = vi.spyOn(api, "post").mockResolvedValue({});
    const put = vi.spyOn(api, "put").mockResolvedValue({});
    const remove = vi.spyOn(api, "delete").mockResolvedValue({});
    await readingsApi.list();
    await readingsApi.one(3);
    await readingsApi.create({ bookId: 7 });
    await readingsApi.addEntry(3, { fromPage: 1, toPage: 2, before: true });
    await readingsApi.update(3, { fromPage: 1, toPage: 2, state: "open" });
    await readingsApi.updateEntry(3, 4, { fromPage: 1, toPage: 2, before: true });
    await readingsApi.deleteEntry(3, 4);
    const query = "timeZone=Europe%2FBerlin";
    expect(get.mock.calls.map(([path]) => path)).toEqual([
      `/book-readings?${query}`,
      `/book-readings/3?${query}`,
    ]);
    for (const [, body] of [...post.mock.calls, ...put.mock.calls]) {
      expect(body).toMatchObject({ timeZone: "Europe/Berlin" });
    }
    expect(remove).toHaveBeenCalledWith(`/book-readings/3/entries/4?${query}`);
  });

  it("falls back to UTC for an unknown zone only", async () => {
    zone("Mars/Base");
    const post = vi.spyOn(api, "post").mockRejectedValueOnce(refused("timeZone"));
    post.mockResolvedValueOnce({});
    await readingsApi.create({ bookId: 7 });
    expect(post).toHaveBeenLastCalledWith("/book-readings", { bookId: 7, timeZone: "UTC" });
    post.mockReset().mockRejectedValue(refused("pages"));
    await expect(readingsApi.create({ bookId: 7 })).rejects.toThrow("pages");
    expect(post).toHaveBeenCalledTimes(1);
  });

  it("allows the pages of the book, of the reading and of both where they connect", () => {
    const book = { from: 5, to: 100 };
    expect(mayUse({ from: 1, to: 100 }, book, { from: 1, to: 50 })).toBe(true);
    expect(mayUse({ from: 5, to: 101 }, book, { from: 1, to: 50 })).toBe(false);
    expect(mayUse({ from: 1, to: 100 }, book, { from: 1, to: 2 })).toBe(false);
  });
});
