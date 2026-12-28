import { createContext, use } from "react";
import type { StudyTool } from "./readerLayout";

/**
 * The surfaces of the reader that show colour tags are light, also in a dark app (roadmap 0044): the German text, and the
 * study tools Grundtext (in the book also "Deutsch") and LXX. Everything else keeps the theme of the app.
 */
export const LightSurfacesContext = createContext(false);

// Trial until a colour layer can be switched on (0044.5f): `?light=1` holds until the page is loaded again, because the
// reader changes the address while turning pages.
const trial = new URLSearchParams(window.location.search).get("light") === "1";

export const useLightTrial = (): boolean => trial;

/** `data-theme` of a surface: of the text, or with `tool` of the content of that study tool. */
export function useLightTheme(tool?: StudyTool): "light" | undefined {
  const on = use(LightSurfacesContext);
  return on && (tool === undefined || tool === "original" || tool === "lxx") ? "light" : undefined;
}
