import { act, renderHook } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { SPEAKER_SETTING_KEY, setSpeakerSetting, useSpeakerSetting } from "./speakerSetting";

afterEach(() => localStorage.clear());

describe("speaker setting", () => {
  it("is off by default, also for an unknown value, and is stored", () => {
    localStorage.setItem(SPEAKER_SETTING_KEY, "rainbow");
    const { result } = renderHook(() => useSpeakerSetting());
    expect(result.current).toBe("off");
    act(() => setSpeakerSetting("jesus"));
    expect(result.current).toBe("jesus");
    expect(localStorage.getItem(SPEAKER_SETTING_KEY)).toBe("jesus");
  });
});
