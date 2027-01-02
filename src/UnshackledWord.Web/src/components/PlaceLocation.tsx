import { useTranslation } from "react-i18next";
import { openStreetMapUrl } from "@/lib/bible/places";
import type { PlaceLocation as Location } from "@/lib/bible/types";

export interface PlaceLocationProps {
  location: Location;
  /** Only today's name or the certainty, for a list that names the source once itself. */
  compact?: boolean;
}

const CANDIDATES_MAX = 3;

/** An unknown place with a modern name is a certain one whose point we must not store (ODbL), so the name counts. */
function LocationText({ location }: { location: Location }) {
  const { t } = useTranslation();
  const { certainty, modernName, candidates } = location;
  if (certainty !== "disputed" && modernName) {
    return (
      <>
        <span className="text-fg-muted">{t("bible.place.today")}: </span>
        <span lang="en">{modernName}</span>
      </>
    );
  }
  if (certainty !== "disputed") return t("bible.place.unknown");
  const names = [...new Set(candidates.map((c) => c.modernName))].slice(0, CANDIDATES_MAX);
  return (
    <>
      {t("bible.place.disputed")}
      {names.length > 0 && (
        <>
          {" "}
          {t("bible.place.suggestions")}: <span lang="en">{names.join(", ")}</span>
        </>
      )}
    </>
  );
}

/** Where a Bible place lies (roadmap 0048.3f): how certain it is, today's name or the suggestions, and the source. */
export function PlaceLocation({ location, compact = false }: PlaceLocationProps) {
  const { t } = useTranslation();
  const text = (
    <p className="text-sm">
      <LocationText location={location} />
    </p>
  );
  if (compact) return text;
  const mapUrl = openStreetMapUrl(location);
  const link = (href: string, label: string) => (
    <a href={href} target="_blank" rel="noopener noreferrer" className="py-1 text-accent underline">
      {label}
    </a>
  );
  return (
    <div className="mt-1">
      {text}
      <p className="flex flex-wrap gap-x-4 text-xs">
        {mapUrl && link(mapUrl, t("bible.place.openStreetMap"))}
        {link(location.sourceUrl, t("bible.place.source"))}
      </p>
    </div>
  );
}
