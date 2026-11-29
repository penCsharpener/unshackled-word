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

/** Attribution under the last verse of the syntax panel (roadmap 0033.5f): MACULA is CC BY 4.0 and must be named. */
export function SyntaxFooter({ language }: { language: "greek" | "hebrew" }) {
  const { t } = useTranslation();
  const source = SOURCES[language];
  return (
    <VerseSidePanel mode="syntax" label={t("bible.sidePanel.syntax.attribution")}>
      <p className="border-t border-border pt-3 text-xs text-fg-muted">
        <Trans
          i18nKey="bible.sidePanel.syntax.footer"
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
