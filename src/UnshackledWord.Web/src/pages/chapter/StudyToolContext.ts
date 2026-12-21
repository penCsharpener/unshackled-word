import { createContext, type ReactNode } from "react";
import type { StudyTool } from "@/lib/bible/readerLayout";

/**
 * What the study sheet shows for a tool and verse: the options and status of the tool, then its content. The page
 * provides it, so the sheet gets the chapter data without the page passing it down as props; only a sheet that shows a
 * tool re-renders with the page.
 */
export type RenderStudyTool = (tool: StudyTool, verse: number, inPlace?: boolean) => ReactNode;

export const StudyToolContext = createContext<RenderStudyTool | undefined>(undefined);
