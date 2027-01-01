import { afterEach, describe, expect, it, vi } from "vitest";
import { json, stubApi } from "@/test/authHelpers";
import { libraryFileApi } from "./file";

afterEach(() => vi.unstubAllGlobals());

describe("libraryFileApi", () => {
  it("always says whether it only previews, and sends the file as `file`", async () => {
    const fetchMock = stubApi({
      "POST /library/import?preview=true": () => json({}),
      "POST /library/import?preview=false": () => json({}),
    });
    const chosen = new File(["{}"], "library-1.json");
    await libraryFileApi.import(chosen, true);
    await libraryFileApi.import(chosen, false);
    expect(fetchMock.mock.calls.map(([url]) => url)).toEqual([
      "/api/library/import?preview=true",
      "/api/library/import?preview=false",
    ]);
    const body = fetchMock.mock.calls[0]?.[1]?.body as FormData;
    expect((body.get("file") as File).name).toBe("library-1.json");
  });
});
