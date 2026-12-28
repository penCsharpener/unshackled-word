/**
 * The styles (or rules) whose place changes when the one at `index` moves by one, with their new `sortOrder`. Two styles swap their
 * numbers; if numbers are not distinct, all are counted anew.
 */
export function moveStyle<T extends { sortOrder: number }>(
  styles: readonly T[],
  index: number,
  by: -1 | 1,
): T[] {
  const moved = styles[index];
  const other = styles[index + by];
  if (!moved || !other) return [];
  const distinct = new Set(styles.map((style) => style.sortOrder)).size === styles.length;
  if (distinct) {
    return [
      { ...moved, sortOrder: other.sortOrder },
      { ...other, sortOrder: moved.sortOrder },
    ];
  }
  const order = [...styles];
  order[index] = other;
  order[index + by] = moved;
  return order.flatMap((style, i) => (style.sortOrder === i ? [] : [{ ...style, sortOrder: i }]));
}
