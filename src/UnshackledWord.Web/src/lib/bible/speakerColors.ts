/** `jesus` red, `1` to `8` the colours of the other speakers, `none` the neutral mark when no colour is free. */
export type SpeakerColor = "jesus" | "1" | "2" | "3" | "4" | "5" | "6" | "7" | "8" | "none";

export const SPEAKER_COLOR_COUNT = 8;

export interface RankedSpeaker {
  id: number;
  /** Fixed rank by words spoken in the whole Bible; absent for Jesus. */
  colorRank?: number | null;
}

/**
 * Colours of the speakers of one chapter (roadmap 0041, 04-reader.md): in the order of the rank every speaker gets the
 * colour `rank mod 8` or the next free one. Pass only speakers that speak in the chapter, not those only named as
 * alternative. The result does not depend on the order of the input.
 */
export function assignSpeakerColors(
  speakers: readonly RankedSpeaker[],
): ReadonlyMap<number, SpeakerColor> {
  const colors = new Map<number, SpeakerColor>();
  const taken = new Set<number>();
  const ranked: { id: number; rank: number }[] = [];
  for (const { id, colorRank } of speakers) {
    if (colorRank == null) colors.set(id, "jesus");
    else ranked.push({ id, rank: colorRank });
  }
  ranked.sort((a, b) => a.rank - b.rank || a.id - b.id);
  for (const { id, rank } of ranked) {
    if (colors.has(id)) continue;
    let color: SpeakerColor = "none";
    for (let step = 0; step < SPEAKER_COLOR_COUNT; step++) {
      const slot = (rank + step) % SPEAKER_COLOR_COUNT;
      if (taken.has(slot)) continue;
      taken.add(slot);
      color = String(slot + 1) as SpeakerColor;
      break;
    }
    colors.set(id, color);
  }
  return colors;
}
