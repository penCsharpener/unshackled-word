/** Opacity steps (0..10, tenths) of the two layers of a tagging cell over the plain surface (`CoverageHeatmap` mode `tagging`). */
export interface TaggingLayers {
  /** Yellow layer (AI-tagged), drawn first. */
  ai: number;
  /** Green layer (confirmed), drawn over the yellow one. */
  ok: number;
}

const STEPS = 10;
const clamp = (value: number, min: number, max: number) => Math.min(max, Math.max(min, value));

/**
 * Mixes the cell colour by word shares: surface (untagged), yellow (AI) and green (confirmed). Green is the top layer with
 * opacity = confirmed share; yellow below it gets opacity = AI share / (1 - confirmed share), so the visible weights are exactly
 * the three shares (no yellow detour when there is no AI: untagged goes straight to green). A share above 0 shows at least one
 * step and a share below 1 at most nine, so a single word is never invisible and "almost done" never looks done.
 */
export function taggingLayers(total: number, ai: number, confirmed: number): TaggingLayers {
  if (total <= 0) return { ai: 0, ok: 0 };
  const okShare = clamp(confirmed / total, 0, 1);
  const aiShare = clamp(ai / total, 0, 1 - okShare);
  const ok =
    okShare === 0 ? 0 : okShare >= 1 ? STEPS : clamp(Math.round(okShare * STEPS), 1, STEPS - 1);
  const rest = 1 - okShare;
  const aiOfRest = rest <= 0 ? 0 : aiShare / rest;
  const aiStep =
    aiShare === 0 ? 0 : aiOfRest >= 1 ? STEPS : clamp(Math.round(aiOfRest * STEPS), 1, STEPS - 1);
  return { ai: aiStep, ok };
}
