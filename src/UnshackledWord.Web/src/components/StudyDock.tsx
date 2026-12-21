import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button, buttonClasses } from "./Button";
import { Icon, type IconName } from "./Icon";

export interface DockTool {
  key: string;
  label: string;
  icon: IconName;
  /** The tool is shown under each verse: a dot on the icon, and the name says so. */
  on?: boolean;
}

export interface StudyDockProps {
  /** accessible name of the bar */
  label: string;
  /** Neighbouring chapters (path and name, e.g. "Philipper 3"); absent at the ends of the Bible. */
  previous?: { path: string; label: string };
  next?: { path: string; label: string };
  tools: readonly DockTool[];
  onTool: (key: string) => void;
}

const SLOT = "flex! min-h-11 min-w-11 flex-col items-center justify-center gap-0.5 px-0! text-xs!";
const CHAPTER = `${buttonClasses({ variant: "ghost", size: "sm" })} ${SLOT} basis-11 text-2xl! leading-none`;

/**
 * Bar at the bottom of the reader below 64rem: `‹` previous chapter, one button per study tool, `›` next chapter. Every
 * button is at least 44 px in both directions. The study sheet covers it. Height is the token `--dock-h`, which the floating
 * button, the toasts and the page end keep clear of. A tool that is switched on under the verses has a dot.
 */
export function StudyDock({ label, previous, next, tools, onTool }: StudyDockProps) {
  const { t } = useTranslation();
  return (
    <nav aria-label={label} className="study-dock font-sans">
      {previous ? (
        <Link
          to={previous.path}
          className={CHAPTER}
          aria-label={t("bible.dock.previous", { reference: previous.label })}
          title={t("bible.dock.previous", { reference: previous.label })}
        >
          <span aria-hidden="true">‹</span>
        </Link>
      ) : (
        <Button
          variant="ghost"
          size="sm"
          disabled
          aria-label={t("bible.dock.noPrevious")}
          title={t("bible.dock.noPrevious")}
          className={CHAPTER}
        >
          <span aria-hidden="true">‹</span>
        </Button>
      )}
      <div className="flex min-w-0 flex-1 justify-evenly">
        {tools.map((tool) => (
          <Button
            key={tool.key}
            data-tool={tool.key}
            variant="ghost"
            size="sm"
            className={`${SLOT} min-w-0 flex-1 text-fg-muted`}
            aria-label={tool.on ? t("bible.dock.toolOn", { tool: tool.label }) : tool.label}
            title={tool.on ? t("bible.dock.toolOn", { tool: tool.label }) : tool.label}
            onClick={() => onTool(tool.key)}
          >
            <span className="relative">
              <Icon name={tool.icon} size="md" />
              {tool.on && (
                <span
                  aria-hidden="true"
                  data-testid="dock-dot"
                  className="absolute -top-0.5 -right-1.5 size-2 rounded-full bg-accent"
                />
              )}
            </span>
            <span className="max-w-full truncate leading-none">{tool.label}</span>
          </Button>
        ))}
      </div>
      {next ? (
        <Link
          to={next.path}
          className={CHAPTER}
          aria-label={t("bible.dock.next", { reference: next.label })}
          title={t("bible.dock.next", { reference: next.label })}
        >
          <span aria-hidden="true">›</span>
        </Link>
      ) : (
        <Button
          variant="ghost"
          size="sm"
          disabled
          aria-label={t("bible.dock.noNext")}
          title={t("bible.dock.noNext")}
          className={CHAPTER}
        >
          <span aria-hidden="true">›</span>
        </Button>
      )}
    </nav>
  );
}
