import { ApiError } from "@/lib/api";

/** The IANA zone of the browser, `UTC` when it does not say. */
export const browserTimeZone = (): string =>
  Intl.DateTimeFormat().resolvedOptions().timeZone || "UTC";

const badRequest = (error: unknown) => error instanceof ApiError && error.status === 400;

/**
 * A call in the time zone of the browser; in UTC when the server does not know that zone. `refused` tells that refusal
 * apart where a request can also be wrong in other ways.
 */
export async function inTimeZone<T>(
  call: (timeZone: string) => Promise<T>,
  refused: (error: unknown) => boolean = badRequest,
): Promise<T> {
  const timeZone = browserTimeZone();
  try {
    return await call(timeZone);
  } catch (error) {
    if (timeZone === "UTC" || !refused(error)) throw error;
    return call("UTC");
  }
}
