/** The style used last in a layer comes first when tagging, per device. */
const key = (layerId: number) => `uw.colorLayer.lastStyle.${layerId}`;

export function lastStyleFirst<T extends { id: number }>(
  layerId: number,
  styles: readonly T[],
): T[] {
  let last = 0;
  try {
    last = Number(window.localStorage.getItem(key(layerId)));
  } catch {
    // private mode: the order of the layer
  }
  return [...styles].sort((a, b) => Number(b.id === last) - Number(a.id === last));
}

export function keepLastStyle(layerId: number, styleId: number): void {
  try {
    window.localStorage.setItem(key(layerId), String(styleId));
  } catch {
    // private mode: nothing to keep
  }
}
