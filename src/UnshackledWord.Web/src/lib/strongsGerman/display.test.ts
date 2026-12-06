import { describe, expect, it } from "vitest";
import { strongsTextView } from "./display";

describe("strongsTextView (display rule of roadmap 0036)", () => {
  const english = "to create";

  it("approved German alone", () => {
    const view = strongsTextView(
      { english, german: "erschaffen", germanStatus: "approved", germanSource: "ai" },
      null,
      false,
    );
    expect(view.approved?.text).toBe("erschaffen");
    expect(view.proposed).toBeUndefined();
    expect(view.showEnglish).toBe(false);
  });

  it("a proposal shows English and German for maintainers, nothing of it for readers", () => {
    const text = { english, german: "schaffen", germanStatus: "proposed" as const };
    const maintainer = strongsTextView(text, null, true);
    expect(maintainer.proposed?.text).toBe("schaffen");
    expect(maintainer.showEnglish).toBe(true);
    const reader = strongsTextView(text, null, false);
    expect(reader.proposed).toBeUndefined();
    expect(reader.showEnglish).toBe(true);
  });

  it("a pending proposal is compared with the approved text", () => {
    const view = strongsTextView(
      {
        english,
        german: "erschaffen",
        germanStatus: "approved",
        proposalPending: true,
        proposedGerman: "schaffen",
      },
      null,
      true,
    );
    expect(view.approved?.text).toBe("erschaffen");
    expect(view.proposed?.text).toBe("schaffen");
    expect(view.showEnglish).toBe(true);
  });

  it("the state of an action wins over the summary", () => {
    const view = strongsTextView(
      { english, german: "schaffen", germanStatus: "proposed" },
      {
        key: "H1254A",
        kind: "lexicon",
        approved: { text: "schaffen", status: "approved", source: "ai", outdated: false },
      },
      true,
    );
    expect(view.approved?.text).toBe("schaffen");
    expect(view.proposed).toBeUndefined();
    expect(view.showEnglish).toBe(false);
  });

  it("no German: English only", () => {
    const view = strongsTextView({ english, englishTruncated: true }, null, true);
    expect(view.showEnglish).toBe(true);
    expect(view.englishTruncated).toBe(true);
    expect(view.approved).toBeUndefined();
  });
});
