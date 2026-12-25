import type { MeasureText } from "@/lib/bible/bookLayout";
import table from "./ebGaramondWidths.json";

/**
 * Stands in for the canvas in tests: advance widths per character in em, read from the shipped EB Garamond files
 * (`hmtx`), without kerning.
 */
export const measureFromTable: MeasureText = (text, semibold = false) => {
  const widths: Record<string, number> = semibold ? table.semibold : table.regular;
  let sum = 0;
  for (const char of text) {
    const width = widths[char];
    if (width === undefined) throw new Error(`no width for "${char}"`);
    sum += width;
  }
  return sum;
};
