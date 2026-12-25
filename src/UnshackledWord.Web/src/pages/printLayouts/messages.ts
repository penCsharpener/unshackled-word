import type { TFunction } from "i18next";
import { ApiError, isRateLimited, rateLimitMessage } from "@/lib/api";
import { PRINT_LAYOUT_LIMITS, type PrintLayoutProblem } from "@/lib/printLayouts/types";

/** The sentence for a refused write: the translated code of the API, else one for the status. */
export function saveErrorMessage(
  t: TFunction,
  error: unknown,
  problem: PrintLayoutProblem | undefined,
  fallback: string,
): string {
  if (isRateLimited(error)) return rateLimitMessage(error);
  if (error instanceof ApiError && error.status === 401) return t("printLayouts.errors.signedOut");
  if (!problem) {
    return error instanceof ApiError && error.status === 403
      ? t("printLayouts.errors.notAllowed")
      : t(fallback);
  }
  return t(`printLayouts.errors.${problem.code}`, {
    ...PRINT_LAYOUT_LIMITS,
    isbn: problem.isbn,
    name: problem.printLayoutName,
    count: problem.pages,
    context:
      problem.code === "isbnInUse" && problem.printLayoutName === undefined ? "hidden" : undefined,
    defaultValue: t(fallback),
  });
}
