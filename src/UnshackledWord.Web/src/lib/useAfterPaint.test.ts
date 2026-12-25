import { act, renderHook } from "@testing-library/react";
import { afterEach, expect, test, vi } from "vitest";
import { useAfterPaint } from "./useAfterPaint";

afterEach(() => vi.useRealTimers());

test("reports after the next frame, only the newest value, nothing after unmounting", () => {
  vi.useFakeTimers({
    toFake: ["requestAnimationFrame", "cancelAnimationFrame", "setTimeout", "clearTimeout"],
  });
  const report = vi.fn();
  const { result, unmount } = renderHook(() => useAfterPaint(report));
  act(() => {
    result.current(1);
    result.current(2);
  });
  expect(report).not.toHaveBeenCalled();
  act(() => vi.advanceTimersByTime(50));
  expect(report.mock.calls).toEqual([[2]]);
  act(() => result.current(3));
  unmount();
  act(() => vi.advanceTimersByTime(50));
  expect(report).toHaveBeenCalledTimes(1);
});
