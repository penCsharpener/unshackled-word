import { useState } from "react";
import { useTranslation } from "react-i18next";
import { mapSectionOf, openStreetMapUrl, toMapPlace } from "@/lib/bible/places";
import type { PlaceLocation as Location } from "@/lib/bible/types";
import { Button } from "./Button";
import { PlaceMap } from "./PlaceMap";

export interface PlaceLocationProps {
  location: Location;
  /** Only today's name or the certainty, for a list that names the source once itself. */
  compact?: boolean;
  /** Name of the place in the Bible; with it, a place on our map gets the button "Karte anzeigen". */
  name?: string;
}

const CANDIDATES_MAX = 3;

/** An unknown place with a modern name is a certain one whose point we must not store (ODbL), so the name counts. */
function LocationText({ location }: { location: Location }) {
  const { t } = useTranslation();
  const { certainty, modernName, candidates, pointKind, radiusMeters } = location;
  if (pointKind === "center" && radiusMeters && modernName) {
    // the modern name is the middle of the search area, not the place itself
    const distance = radiusMeters < 1000 ? `${radiusMeters} m` : `${radiusMeters / 1000} km`;
    return (
      <>
        <span className="text-fg-muted">{t("bible.place.within", { distance })} </span>
        <span lang="en">{modernName}</span>
      </>
    );
  }
  if (certainty !== "disputed" && modernName) {
    return (
      <>
        <span className="text-fg-muted">
          {pointKind === "settlement" ? t("bible.place.inside") : `${t("bible.place.today")}:`}{" "}
        </span>
        <span lang="en">{modernName}</span>
      </>
    );
  }
  if (certainty === "secure") return t("bible.place.approximate");
  if (certainty === "unknown") return t("bible.place.unknown");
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

/** Owns whether its map is open, so opening renders nothing else of the word detail. */
function LocationMap({ location, name }: { location: Location; name: string }) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const place = toMapPlace(location.sourceUrl, name, location);
  const section = place && mapSectionOf(place);
  if (!section) return null;
  return (
    <div className="my-1">
      <Button size="sm" variant="secondary" aria-expanded={open} onClick={() => setOpen(!open)}>
        {t(open ? "bible.place.hideMap" : "bible.place.showMap")}
      </Button>
      {open && (
        <div className="mt-2">
          <PlaceMap places={[place]} section={section} label={t("bible.place.map", { name })} />
        </div>
      )}
    </div>
  );
}

/** Where a Bible place lies (roadmap 0048.3f): how certain it is, today's name or the suggestions, and the source. */
export function PlaceLocation({ location, compact = false, name }: PlaceLocationProps) {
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
      {name && <LocationMap location={location} name={name} />}
      <p className="flex flex-wrap gap-x-4 text-xs">
        {mapUrl && link(mapUrl, t("bible.place.openStreetMap"))}
        {link(location.sourceUrl, t("bible.place.source"))}
      </p>
    </div>
  );
}
