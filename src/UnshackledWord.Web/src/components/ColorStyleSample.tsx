import { memo, useMemo } from "react";
import { useTranslation } from "react-i18next";
import type { PlacedRun } from "@/lib/bible/colorShapes";
import { letterClasses, runsOfMarks } from "@/lib/colorLayers/marks";
import type { ColorMarks } from "@/lib/colorLayers/types";
import { ColorTagLayer } from "./ColorTagLayer";

export interface ColorStyleSampleProps {
  /** A style or the draft of one; keep the object stable, a new one measures again. */
  marks: ColorMarks;
  /** What is shown in the style, e.g. its meaning; default: a neutral word. */
  text?: string;
  /**
   * `word` (default): inline, all of the text is marked. `lines`: a neutral text over three lines per script.
   * `verse`: `words` as running text, of which those at the indexes `marked` are marked.
   */
  variant?: "word" | "lines" | "verse";
  words?: readonly string[];
  marked?: readonly number[];
}

/** Neutral texts, and which of their words are marked: from the middle of a line to the middle of the third. */
const LINES = [
  {
    lang: "de",
    from: 3,
    to: 15,
    words:
      "Hier steht ein Satz als Muster. Er läuft über drei Zeilen, damit man sieht, wie der Stil am Ende einer Zeile aussieht.".split(
        " ",
      ),
  },
  {
    lang: "grc",
    from: 2,
    to: 13,
    words:
      "ἄλφα βῆτα γάμμα δέλτα ἒψιλόν ζῆτα ἦτα θῆτα ἰῶτα κάππα λάμβδα μῦ νῦ ξῖ ὂμικρόν πῖ ῥῶ σίγμα ταῦ".split(
        " ",
      ),
  },
  {
    lang: "he",
    from: 3,
    to: 17,
    words: "אָלֶף בֵּית גִּימֶל דָּלֶת הֵא וָו זַיִן חֵית טֵית יוֹד כַּף לָמֶד מֵם נוּן סָמֶךְ עַיִן פֵּא צָדִי קוֹף".split(" "),
  },
] as const;

/** How a style of a colour layer looks (roadmap 0044), on a light ground of its own: the colours have no dark variant. */
export const ColorStyleSample = memo(function ColorStyleSample({
  marks,
  text,
  variant = "word",
  words: verse = [],
  marked = [],
}: ColorStyleSampleProps) {
  const { t } = useTranslation();
  if (variant === "verse") {
    return (
      <div
        data-theme="light"
        className="rounded-md border border-border bg-bg px-4 py-2 font-scripture text-base leading-relaxed"
      >
        <MarkedWords words={verse} marks={marks} ranges={rangesOf(marked)} />
      </div>
    );
  }
  if (variant === "lines") {
    return (
      <div
        data-theme="light"
        className="flex flex-wrap gap-x-6 gap-y-3 rounded-lg border border-border bg-bg px-5 py-4 text-lg leading-relaxed"
      >
        {LINES.map(({ lang, from, to, words }) => (
          <div
            key={lang}
            lang={lang}
            dir={lang === "he" ? "rtl" : "ltr"}
            className={`w-72 max-w-full px-3 ${lang === "de" ? "font-scripture" : "font-original"}`}
          >
            <MarkedWords
              words={words}
              marks={marks}
              ranges={[[from, to]]}
              pointed={lang === "he"}
            />
          </div>
        ))}
      </div>
    );
  }
  const words = (text ?? t("colorLayers.sampleWord")).trim().split(/\s+/);
  return (
    <span
      data-theme="light"
      className="inline-block max-w-full break-words rounded-md border border-border bg-bg py-0.5 pr-3.5 pl-2.5 align-middle font-scripture text-base leading-relaxed"
    >
      <MarkedWords words={words} marks={marks} ranges={[[0, words.length - 1]]} />
    </span>
  );
});

/** Neighbouring indexes as one range: a mark goes over the space between them. */
function rangesOf(indexes: readonly number[]): [number, number][] {
  const ranges: [number, number][] = [];
  for (const index of [...indexes].sort((a, b) => a - b)) {
    const last = ranges.at(-1);
    if (last && index <= last[1] + 1) last[1] = index;
    else ranges.push([index, index]);
  }
  return ranges;
}

interface MarkedWordsProps {
  words: readonly string[];
  marks: ColorMarks;
  /** First and last index of every marked stretch. */
  ranges: readonly (readonly [number, number])[];
  pointed?: boolean;
}

function MarkedWords({ words, marks, ranges, pointed }: MarkedWordsProps) {
  const runs = useMemo<PlacedRun[]>(
    () => ranges.flatMap(([from, to]) => runsOfMarks(marks, from, to)),
    [marks, ranges],
  );
  const letters = letterClasses(marks);
  return (
    <span className="relative block">
      <ColorTagLayer runs={runs} pointed={pointed} />
      <span className="relative">
        {words.map((word, index) => (
          // biome-ignore lint/suspicious/noArrayIndexKey: words of a fixed text
          <span key={index}>
            {index > 0 && " "}
            <span
              data-tag-word
              className={
                letters && ranges.some(([from, to]) => index >= from && index <= to)
                  ? letters
                  : undefined
              }
            >
              {word}
            </span>
          </span>
        ))}
      </span>
    </span>
  );
}
