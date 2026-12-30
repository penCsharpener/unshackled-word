import { useQuery } from "@tanstack/react-query";
import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { strongsQuery } from "@/lib/colorLayers/queries";
import type { StrongsKeyValue } from "@/lib/composition/review";
import { useStableCallbacks } from "@/lib/useStableCallbacks";
import { Button } from "./Button";
import { StrongsKeyPicker } from "./StrongsKeyPicker";

export interface StrongsKeyChipsProps {
  label: string;
  keys: readonly string[];
  /** Gets the keys as they are now: entries picked in quick succession must not undo each other. */
  onChange: (update: (keys: string[]) => string[]) => void;
}

/** The chosen Strong's numbers as lemmas, and the search that adds them. */
export function StrongsKeyChips({ label, keys, onChange }: StrongsKeyChipsProps) {
  const { remove } = useStableCallbacks({
    remove: (strongs: string) =>
      onChange((current) => current.filter((other) => other !== strongs)),
  });
  const add = (value: StrongsKeyValue | null) => {
    if (!value) return;
    onChange((current) =>
      current.includes(value.strongs) ? current : [...current, value.strongs],
    );
  };
  return (
    <div className="flex flex-col gap-1">
      <div className="md:max-w-md">
        <StrongsKeyPicker
          source="public"
          label={label}
          value={null}
          onChange={add}
          picked={keys}
          onUnpick={remove}
        />
      </div>
      {keys.length > 0 && (
        <ul className="flex flex-wrap gap-2" aria-label={label}>
          {keys.map((key) => (
            <KeyChip key={key} strongs={key} onRemove={remove} />
          ))}
        </ul>
      )}
    </div>
  );
}

const KeyChip = memo(function KeyChip({
  strongs,
  onRemove,
}: {
  strongs: string;
  onRemove: (strongs: string) => void;
}) {
  const { t } = useTranslation();
  const entry = useQuery(strongsQuery(strongs)).data;
  return (
    <li className="flex items-center gap-1 rounded-md border border-border bg-bg py-0.5 pr-1 pl-2 text-sm">
      <Link
        to={`/bible/strongs/${encodeURIComponent(strongs)}`}
        title={strongs}
        className="font-original text-accent hover:underline"
      >
        {entry?.lemma || strongs}
      </Link>
      <Button
        size="sm"
        variant="ghost"
        aria-label={t("colorLayers.rule.removeKey", { key: strongs })}
        onClick={() => onRemove(strongs)}
      >
        <span aria-hidden="true">✕</span>
      </Button>
    </li>
  );
});
