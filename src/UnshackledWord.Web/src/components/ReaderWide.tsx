import { type ReactNode, useLayoutEffect, useRef } from "react";

export interface ReaderWideProps {
  children: ReactNode;
}

/**
 * Lets a block inside the 65ch reader column use the whole reader width (the content box of `<main>`) from 64rem up,
 * e.g. the mapping editor; below that it is as wide as the column. The shift and width are measured on mount and
 * whenever `<main>` resizes.
 */
export function ReaderWide({ children }: ReaderWideProps) {
  const ref = useRef<HTMLDivElement>(null);

  useLayoutEffect(() => {
    const el = ref.current;
    const main = el?.closest("main");
    const parent = el?.parentElement;
    if (!el || !main || !parent) return;
    function measure() {
      if (!el || !main || !parent) return;
      const style = getComputedStyle(main);
      const left = main.getBoundingClientRect().left + parseFloat(style.paddingLeft);
      const width =
        main.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight);
      // measured pixel values: the only ones that cannot be design tokens
      el.style.setProperty(
        "--reader-wide-shift",
        `${left - parent.getBoundingClientRect().left}px`,
      );
      el.style.setProperty("--reader-wide-w", `${width}px`);
    }
    measure();
    if (typeof ResizeObserver === "undefined") return;
    const observer = new ResizeObserver(measure);
    observer.observe(main);
    observer.observe(parent);
    return () => observer.disconnect();
  }, []);

  return (
    <div ref={ref} className="reader-wide">
      {children}
    </div>
  );
}
