import { act, renderHook } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { DEFAULT_BOOK_GEOMETRY } from "./bookLayout";
import {
  BOOK_GEOMETRY_KEY,
  BOOK_STAGE_KEY,
  BOOK_TEXT_KEY,
  bookTextsOf,
  DEFAULT_BOOK_STAGE,
  nextBookText,
  parseBookGeometry,
  parseBookStage,
  parseBookText,
  resetBookSettings,
  setBookGeometry,
  setBookStage,
  shownBookText,
  useBookGeometry,
  useBookStageSettings,
  useBookTextChoice,
} from "./bookSettings";

afterEach(() => {
  resetBookSettings();
  localStorage.clear();
  vi.restoreAllMocks();
});

const stored = (key: string) => JSON.parse(localStorage.getItem(key) ?? "null");

describe("book settings", () => {
  it.each([null, "", "{", "7", "null", '"x"', "[]"])("takes the defaults for %j", (raw) => {
    expect(parseBookGeometry(raw)).toEqual(DEFAULT_BOOK_GEOMETRY);
    expect(parseBookStage(raw)).toEqual(DEFAULT_BOOK_STAGE);
  });

  it("replaces each value that is out of range or of another kind", () => {
    const bad = { columns: 3, linesPerColumn: 29, columnWidth: 15.5, versePerLine: "yes" };
    expect(parseBookGeometry(JSON.stringify(bad))).toEqual(DEFAULT_BOOK_GEOMETRY);
    expect(parseBookGeometry('{"linesPerColumn":40.5,"columnWidth":"20"}')).toEqual(
      DEFAULT_BOOK_GEOMETRY,
    );
    expect(parseBookGeometry('{"columns":1,"linesPerColumn":70,"columnWidth":45}')).toEqual({
      columns: 1,
      linesPerColumn: 70,
      columnWidth: 34,
      versePerLine: false,
      versePerLineChapters: "",
      chapterInMargin: false,
      indentParagraphs: false,
    });
    expect(
      parseBookGeometry(
        '{"versePerLineChapters":"20010-20012 x 19023 20013","chapterInMargin":true}',
      ),
    ).toMatchObject({ versePerLineChapters: "19023 20010-20013", chapterInMargin: true });
    expect(parseBookStage('{"maxPages":1,"minFont":21}')).toEqual({ maxPages: 1, minFont: 12 });
    expect(parseBookStage('{"maxPages":"1","minFont":20}')).toEqual({ maxPages: 2, minFont: 20 });
  });

  it("stores per browser, keeps the same object while nothing changes and resets", () => {
    const geometry = renderHook(() => useBookGeometry());
    const stage = renderHook(() => useBookStageSettings());
    const first = geometry.result.current;
    act(() => setBookStage({ maxPages: 1 }));
    expect(geometry.result.current).toBe(first);
    expect(stage.result.current).toEqual({ maxPages: 1, minFont: 12 });
    act(() => setBookGeometry({ linesPerColumn: 40 }));
    expect(stored(BOOK_GEOMETRY_KEY)).toEqual({ ...DEFAULT_BOOK_GEOMETRY, linesPerColumn: 40 });
    expect(stored(BOOK_STAGE_KEY)).toEqual({ maxPages: 1, minFont: 12 });
    act(() => resetBookSettings());
    expect(geometry.result.current).toEqual(DEFAULT_BOOK_GEOMETRY);
    expect(stage.result.current).toEqual(DEFAULT_BOOK_STAGE);
    expect(localStorage.getItem(BOOK_GEOMETRY_KEY)).toBeNull();
    expect(localStorage.getItem(BOOK_STAGE_KEY)).toBeNull();
  });

  it("brings its own width with another number of columns", () => {
    const { result } = renderHook(() => useBookGeometry());
    act(() => setBookGeometry({ columnWidth: 22 }));
    act(() => setBookGeometry({ columns: 1 }));
    expect(result.current.columnWidth).toBe(34);
    act(() => setBookGeometry({ columnWidth: 28 }));
    act(() => setBookGeometry({ columns: 1 }));
    expect(result.current.columnWidth).toBe(28);
    act(() => setBookGeometry({ columns: 2 }));
    expect(result.current.columnWidth).toBe(19);
  });

  it("works for the page view when storage is unavailable", () => {
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new Error("denied");
    });
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new Error("denied");
    });
    const { result } = renderHook(() => useBookGeometry());
    act(() => setBookGeometry({ linesPerColumn: 33 }));
    expect(result.current.linesPerColumn).toBe(33);
  });

  it("stores the text of the pages and goes through the texts", () => {
    localStorage.clear();
    const { result } = renderHook(() => useBookTextChoice());
    expect(result.current).toBe("de");
    act(() => nextBookText(bookTextsOf(40)));
    expect(result.current).toBe("original");
    expect(parseBookText(localStorage.getItem(BOOK_TEXT_KEY))).toBe("original");
    act(() => nextBookText(bookTextsOf(40)));
    expect(result.current).toBe("de");
    expect(localStorage.getItem(BOOK_TEXT_KEY)).toBeNull();
    for (const damaged of ["original", '"latin"', "3", "{"])
      expect(parseBookText(damaged)).toBe("de");
  });

  it("offers the LXX up to Malachi and keeps the choice in the New Testament", () => {
    localStorage.clear();
    const { result } = renderHook(() => useBookTextChoice());
    expect(bookTextsOf(39)).toEqual(["de", "original", "lxx"]);
    expect(bookTextsOf(40)).toEqual(["de", "original"]);
    for (const next of ["original", "lxx"]) {
      act(() => nextBookText(bookTextsOf(39)));
      expect(result.current).toBe(next);
    }
    expect(shownBookText("lxx", bookTextsOf(39))).toBe("lxx");
    expect(shownBookText("lxx", bookTextsOf(40))).toBe("original");
    // what is shown there is the original text: the next one is German
    act(() => nextBookText(bookTextsOf(40)));
    expect(result.current).toBe("de");
  });
});
