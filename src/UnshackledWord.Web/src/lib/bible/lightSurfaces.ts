import { createContext, use } from "react";
import type { StudyTool } from "./readerLayout";

/**
 * The surfaces of the reader that show colour tags are light, also in a dark app (roadmap 0044): the German text, and the
 * study tools Grundtext (in the book also "Deutsch") and LXX. Everything else keeps the theme of the app.
 */
export const LightSurfacesContext = createContext(false);

/** `data-theme` of a surface: of the text, or with `tool` of the content of that study tool. */
export function useLightTheme(tool?: StudyTool): "light" | undefined {
  const on = use(LightSurfacesContext);
  return on && (tool === undefined || tool === "original" || tool === "lxx") ? "light" : undefined;
}
