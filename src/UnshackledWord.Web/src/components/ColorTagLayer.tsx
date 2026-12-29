import { memo, useLayoutEffect, useRef, useState } from "react";
import {
  type ColumnWords,
  type Measured,
  measureColumn,
  measureWords,
} from "@/lib/bible/colorMeasure";
import {
  type PaletteColor,
  type PlacedRun,
  type ShapeOptions,
  type TagShape,
  tagShapes,
} from "@/lib/bible/colorShapes";
import { tagPaint } from "@/lib/colorLayers/paint";

const FILL: Record<PaletteColor, string> = {
  yellow: "fill-tag-yellow-fill",
  orange: "fill-tag-orange-fill",
  red: "fill-tag-red-fill",
  pink: "fill-tag-pink-fill",
  purple: "fill-tag-purple-fill",
  blue: "fill-tag-blue-fill",
  teal: "fill-tag-teal-fill",
  green: "fill-tag-green-fill",
  brown: "fill-tag-brown-fill",
  grey: "fill-tag-grey-fill",
};

const STROKE: Record<PaletteColor, string> = {
  yellow: "stroke-tag-yellow-line",
  orange: "stroke-tag-orange-line",
  red: "stroke-tag-red-line",
  pink: "stroke-tag-pink-line",
  purple: "stroke-tag-purple-line",
  blue: "stroke-tag-blue-line",
  teal: "stroke-tag-teal-line",
  green: "stroke-tag-green-line",
  brown: "stroke-tag-brown-line",
  grey: "stroke-tag-grey-line",
};

interface Drawing {
  shapes: TagShape[];
  viewBox?: string;
}

const NOTHING: Drawing = { shapes: [] };

export interface ColorTagLayerProps extends Omit<ShapeOptions, "first"> {
  /** The marks with their places (`placeRuns`); a stable array, a new one measures again. */
  runs: readonly PlacedRun[];
  /** Running index of the first word on this surface. */
  first?: number;
  /** Selector of the word elements in the parent, in reading order. */
  words?: string;
  /** Measures only while the parent is near the viewport. */
  lazy?: boolean;
  /** The words stand in lines of different distances. */
  freeLines?: boolean;
  /**
   * The surface of a book column instead: `first` and `words` come from it. Its lines are fixed and its lengths are em,
   * so zooming only scales the drawing and measures nothing. Must be stable.
   */
  column?: ColumnWords;
}

/**
 * The surface behind a text that draws its colour tags (roadmap 0044): SVG, so no mark takes room and no word renders.
 * Put it first into a `relative` parent and the words into a `relative` element after it. It measures the words again when
 * the parent changes its size, a font arrives or the text changes.
 */
export const ColorTagLayer = memo(function ColorTagLayer({
  runs,
  first = 0,
  words = "[data-tag-word]",
  marginSide,
  throughGaps,
  underlines,
  pointed,
  marginGap,
  lazy,
  freeLines,
  column,
}: ColorTagLayerProps) {
  const ref = useRef<SVGSVGElement>(null);
  const [{ shapes, viewBox }, setDrawing] = useState<Drawing>(NOTHING);

  useLayoutEffect(() => {
    const svg = ref.current;
    const host = svg?.parentElement;
    if (!svg || !host) return;
    let near = !lazy || typeof IntersectionObserver === "undefined";
    // size of the last measurement in em
    let size: readonly [number, number] | undefined;
    const sizeNow = (): [number, number] => {
      const em = Number.parseFloat(getComputedStyle(host).fontSize) || 16;
      return [host.offsetWidth / em, host.offsetHeight / em];
    };
    const measure = () => {
      if (!near) return;
      let measured: Measured | undefined;
      if (runs.length > 0) {
        measured = column
          ? measureColumn(host, column)
          : measureWords(host, [...host.querySelectorAll(words)], freeLines);
      }
      size = column && measured ? sizeNow() : undefined;
      const next: Drawing = measured
        ? {
            shapes: tagShapes(measured.boxes, runs, measured.surface, {
              first: column?.first ?? first,
              marginSide,
              marginGap,
              throughGaps,
              underlines,
              pointed,
              ...measured.options,
            }),
            viewBox: column
              ? `0 0 ${measured.surface.width} ${measured.surface.height}`
              : undefined,
          }
        : NOTHING;
      setDrawing((current) => (JSON.stringify(current) === JSON.stringify(next) ? current : next));
    };
    const resized = () => {
      if (size) {
        const [width, height] = sizeNow();
        // a zoomed column is the same column
        if (Math.abs(width - size[0]) < 0.1 && Math.abs(height - size[1]) < 0.1) return;
      }
      measure();
    };
    measure();
    if (runs.length === 0) return;

    const visible = near
      ? undefined
      : new IntersectionObserver(
          (entries) => {
            near = !!entries.at(-1)?.isIntersecting;
            measure();
          },
          { rootMargin: "50% 0px" },
        );
    visible?.observe(host);

    const resize = typeof ResizeObserver === "undefined" ? undefined : new ResizeObserver(resized);
    resize?.observe(host);
    // an arriving marker can move words without changing the height; the shapes themselves do not count
    const text = new MutationObserver((records) => {
      if (records.some((record) => !svg.contains(record.target))) measure();
    });
    text.observe(host, { childList: true, characterData: true, subtree: true });
    document.fonts?.addEventListener("loadingdone", measure);
    return () => {
      visible?.disconnect();
      resize?.disconnect();
      text.disconnect();
      document.fonts?.removeEventListener("loadingdone", measure);
    };
  }, [
    runs,
    first,
    words,
    marginSide,
    marginGap,
    throughGaps,
    underlines,
    pointed,
    lazy,
    freeLines,
    column,
  ]);

  return (
    <svg
      ref={ref}
      aria-hidden="true"
      viewBox={viewBox}
      preserveAspectRatio={viewBox && "none"}
      className="pointer-events-none absolute inset-0 size-full overflow-visible"
    >
      {shapes.map((shape, index) => {
        // biome-ignore lint/suspicious/noArrayIndexKey: shapes have no identity, a changed one is drawn anew
        return <Shape key={index} shape={shape} />;
      })}
    </svg>
  );
});

function Shape({ shape }: { shape: TagShape }) {
  if (shape.type === "area") {
    const { x, y, width, height, color } = shape;
    return (
      <rect
        x={x}
        y={y}
        width={width}
        height={height}
        {...tagPaint(color, FILL, "tag-custom-fill")}
      />
    );
  }
  if (shape.type === "path") {
    return (
      <path
        d={shape.d}
        fill="none"
        strokeWidth={shape.width}
        {...tagPaint(shape.color, STROKE, "tag-custom-stroke")}
      />
    );
  }
  const { x1, y1, x2, y2, width, dots, color } = shape;
  return (
    <line
      x1={x1}
      y1={y1}
      x2={x2}
      y2={y2}
      strokeWidth={width}
      strokeLinecap={dots === undefined ? undefined : "round"}
      strokeDasharray={dots === undefined ? undefined : `0 ${dots}`}
      {...tagPaint(color, STROKE, "tag-custom-stroke")}
    />
  );
}
