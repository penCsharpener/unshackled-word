import { useTranslation } from "react-i18next";

const SECTIONS = [
  {
    id: "features",
    items: ["reader", "links", "lxx", "search", "learn", "notes", "revision"],
  },
  { id: "roles", items: ["reader", "user", "maintainer", "admin"] },
  { id: "quality", items: ["mapping", "language", "source", "care"] },
] as const;

const SOURCES = [
  { key: "macula.greek", href: "https://github.com/Clear-Bible/macula-greek" },
  { key: "macula.hebrew", href: "https://github.com/Clear-Bible/macula-hebrew" },
  { key: "strongs", href: "https://github.com/openscriptures/strongs" },
  {
    key: "speakers",
    href: "https://github.com/Clear-Bible/speaker-quotations/",
    licence: "https://creativecommons.org/licenses/by/4.0/",
  },
  { key: "glyssen", href: "/licenses/Glyssen-MIT.txt" },
  {
    key: "places",
    href: "https://github.com/openbibleinfo/Bible-Geocoding-Data",
    licence: "https://creativecommons.org/licenses/by/4.0/",
  },
  { key: "stepLexicon", href: "https://www.stepbible.org" },
  { key: "strongsGerman", href: "https://creativecommons.org/licenses/by-sa/4.0/" },
  { key: "ebGaramond", href: "/licenses/EBGaramond-OFL.txt" },
  { key: "notoSerifHebrew", href: "/licenses/NotoSerifHebrew-OFL.txt" },
  { key: "hyphenation", href: "/licenses/hyph-de-1996-MIT.txt" },
] as const;

export function AboutPage() {
  const { t } = useTranslation();

  return (
    <section className="grid max-w-page gap-8">
      <header>
        <h1 className="font-scripture text-4xl font-semibold">{t("about.title")}</h1>
        <p className="mt-4 text-lg text-fg-muted">{t("about.lead")}</p>
      </header>
      <section aria-labelledby="about-purpose">
        <h2 id="about-purpose" className="text-2xl font-semibold">
          {t("about.purpose.title")}
        </h2>
        <p className="mt-2">{t("about.purpose.text")}</p>
      </section>
      {SECTIONS.map((section) => (
        <section key={section.id} aria-labelledby={`about-${section.id}`}>
          <h2 id={`about-${section.id}`} className="text-2xl font-semibold">
            {t(`about.${section.id}.title`)}
          </h2>
          <ul className="mt-2 grid gap-2">
            {section.items.map((item) => (
              <li key={item}>
                <strong>{t(`about.${section.id}.${item}.name`)}:</strong>{" "}
                {t(`about.${section.id}.${item}.text`)}
              </li>
            ))}
          </ul>
        </section>
      ))}
      <section aria-labelledby="about-sources">
        <h2 id="about-sources" className="text-2xl font-semibold">
          {t("about.sources.title")}
        </h2>
        <p className="mt-2">{t("about.sources.lead")}</p>
        <ul className="mt-2 grid gap-2">
          {SOURCES.map((source) => (
            <li key={source.key}>
              <strong>{t(`about.sources.${source.key}.name`)}:</strong>{" "}
              {t(`about.sources.${source.key}.text`)}{" "}
              <a
                href={source.href}
                target="_blank"
                rel="noreferrer"
                className="text-accent underline"
              >
                {source.href}
              </a>
              {"licence" in source && (
                <>
                  {" "}
                  <a
                    href={source.licence}
                    target="_blank"
                    rel="noreferrer"
                    className="text-accent underline"
                  >
                    {t(`about.sources.${source.key}.licence`)}
                  </a>
                </>
              )}
            </li>
          ))}
        </ul>
      </section>
      <section aria-labelledby="about-join">
        <h2 id="about-join" className="text-2xl font-semibold">
          {t("about.join.title")}
        </h2>
        <p className="mt-2">{t("about.join.text")}</p>
      </section>
    </section>
  );
}
