import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, renderHook, waitFor } from "@testing-library/react";
import type { ReactNode } from "react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { ToastProvider } from "@/components/Toast";
import { AuthProvider, useAuth } from "@/lib/auth/AuthContext";
import { usePasses, usePassOverview } from "./queries";
import { useChapterReading } from "./useChapterReading";

const verses = [1, 2, 3];
const john3 = { bookId: 43, chapter: 3 };

/** Everything a page of reading progress shows, as one hook. */
function useEverything() {
  const { user, refresh, logout } = useAuth();
  const passes = usePasses().data;
  const overview = usePassOverview(7).data;
  const { reading } = useChapterReading(john3, user !== null, verses);
  return { user, refresh, logout, passes, overview, reading };
}

describe("reading progress after a change of account", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("never shows the data of the user before", async () => {
    let userId = 1;
    /** answers for user 2 stay out, so only a cache could show something */
    const never = new Promise<Response>(() => {});
    vi.stubGlobal(
      "fetch",
      vi.fn(async (input: RequestInfo | URL) => {
        const url = String(input);
        const json = (body: unknown) => new Response(JSON.stringify(body));
        if (url.includes("/auth/me")) return json({ userId, email: "a@b.c", displayName: "A" });
        if (url.includes("/auth/")) return json({});
        if (userId === 2) return never;
        if (url.endsWith("/overview")) return json({ passId: 7, books: [], read: 1, total: 3 });
        if (url.endsWith("/passes")) return json({ passes: [{ id: 7, name: "Durchgang 1" }] });
        return json({ passId: 7, verses: [1] });
      }),
    );
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    const wrapper = ({ children }: { children: ReactNode }) => (
      <QueryClientProvider client={client}>
        <ToastProvider>
          <AuthProvider>{children}</AuthProvider>
        </ToastProvider>
      </QueryClientProvider>
    );
    const { result } = renderHook(useEverything, { wrapper });
    await waitFor(() => {
      expect(result.current.passes).toHaveLength(1);
      expect(result.current.overview?.read).toBe(1);
      expect(result.current.reading?.store.isRead(1)).toBe(true);
    });

    await act(() => result.current.logout());
    expect(result.current.reading).toBeUndefined();
    userId = 2;
    await act(() => result.current.refresh());
    expect(result.current.user?.userId).toBe(2);
    expect(result.current.passes).toBeUndefined();
    expect(result.current.overview).toBeUndefined();
    expect(result.current.reading).toBeUndefined();
  });
});
