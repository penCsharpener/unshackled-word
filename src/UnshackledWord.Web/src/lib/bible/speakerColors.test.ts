import { describe, expect, it } from "vitest";
import { assignSpeakerColors, type RankedSpeaker } from "./speakerColors";

const colorsOf = (speakers: RankedSpeaker[]) =>
  Object.fromEntries([...assignSpeakerColors(speakers)].sort(([a], [b]) => a - b));

describe("assignSpeakerColors", () => {
  it("gives the colour of the rank", () => {
    expect(
      colorsOf([
        { id: 1, colorRank: 0 },
        { id: 2, colorRank: 2 },
        { id: 3, colorRank: 15 },
      ]),
    ).toEqual({ 1: "1", 2: "3", 3: "8" });
  });

  it("keeps Jesus out of the ranking", () => {
    expect(colorsOf([{ id: 1 }, { id: 2, colorRank: 0 }, { id: 3, colorRank: null }])).toEqual({
      1: "jesus",
      2: "1",
      3: "jesus",
    });
  });

  it("passes a taken colour on to the next free one, the frequent speaker first", () => {
    expect(
      colorsOf([
        { id: 1, colorRank: 15 },
        { id: 2, colorRank: 7 },
        { id: 3, colorRank: 8 },
      ]),
    ).toEqual({ 2: "8", 3: "1", 1: "2" });
  });

  it("marks the ninth speaker as neutral", () => {
    const speakers = Array.from({ length: 10 }, (_, i) => ({ id: i + 1, colorRank: i }));
    expect(Object.values(colorsOf(speakers))).toEqual([
      "1",
      "2",
      "3",
      "4",
      "5",
      "6",
      "7",
      "8",
      "none",
      "none",
    ]);
  });

  it("does not depend on the order of the input", () => {
    const speakers = [
      { id: 1, colorRank: 9 },
      { id: 2, colorRank: 1 },
      { id: 3, colorRank: 17 },
      { id: 4 },
    ];
    expect(colorsOf([...speakers].reverse())).toEqual(colorsOf(speakers));
  });
});
