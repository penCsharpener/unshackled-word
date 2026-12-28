import { Trans, useTranslation } from "react-i18next";
import { VerseSidePanel } from "@/components/VerseSidePanel";

const SOURCES = {
  greek: {
    key: "bible.sidePanel.syntax.datasetGreek",
    url: "https://github.com/Clear-Bible/macula-greek",
  },
  hebrew: {
    key: "bible.sidePanel.syntax.datasetHebrew",
    url: "https://github.com/Clear-Bible/macula-hebrew",
  },
} as const;

export interface MaculaFooterProps {
  /** `lxx`: the links between the Septuagint and the Hebrew words (roadmap 0043.5f). */
  tool: "syntax" | "lxx";
  language: "greek" | "hebrew";
}

/** Attribution under the last verse of a panel with MACULA data (roadmap 0033.5f): it is CC BY 4.0 and must be named. */
export function MaculaFooter({ tool, language }: MaculaFooterProps) {
  const { t } = useTranslation();
  const source = SOURCES[language];
  return (
    <VerseSidePanel mode={tool} label={t(`bible.sidePanel.${tool}.attribution`)}>
      <p className="border-t border-border pt-3 text-xs text-fg-muted">
        <Trans
          i18nKey={`bible.sidePanel.${tool}.footer`}
          values={{ dataset: t(source.key) }}
          components={{
            dataset: (
              // biome-ignore lint/a11y/useAnchorContent: Trans fills the children
              <a
                href={source.url}
                target="_blank"
                rel="noopener noreferrer"
                className="text-accent underline"
              />
            ),
          }}
        />
      </p>
    </VerseSidePanel>
  );
}
