/**
 * Ref callback that keeps the height of an element in a CSS custom property of the root while it is mounted.
 * Create it once per property at module level, so the ref stays stable.
 */
export function publishHeight(property: `--${string}`) {
  return (element: HTMLElement | null) => {
    if (!element) return;
    const root = document.documentElement;
    const publish = () => root.style.setProperty(property, `${element.offsetHeight}px`);
    publish();
    const observer =
      typeof ResizeObserver === "undefined" ? undefined : new ResizeObserver(publish);
    observer?.observe(element);
    return () => {
      observer?.disconnect();
      root.style.removeProperty(property);
    };
  };
}
