import { useLayoutEffect, useRef, useState } from "react";

/**
 * The same functions for the whole life of the component, each calling the version of the last render. For memoized
 * children whose handlers need page state: they do not re-render when that state changes.
 */
export function useStableCallbacks<T extends { [K in keyof T]: (...args: never[]) => unknown }>(
  callbacks: T,
): T {
  const latest = useRef(callbacks);
  useLayoutEffect(() => {
    latest.current = callbacks;
  });
  const [stable] = useState(
    () =>
      Object.fromEntries(
        (Object.keys(callbacks) as (keyof T)[]).map((name) => [
          name,
          (...args: never[]) => latest.current[name](...args),
        ]),
      ) as T,
  );
  return stable;
}
