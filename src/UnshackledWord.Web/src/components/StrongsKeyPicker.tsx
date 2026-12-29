import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { ApiError, describeApiErrors } from "@/lib/api";
import { bibleApi } from "@/lib/bible/api";
import { normalizeStrongsKey, type StrongsKeyValue } from "@/lib/composition/review";
import { compositionReviewApi } from "@/lib/composition/reviewApi";
import { grammarApi } from "@/lib/grammar/api";
import { useOriginalSearch } from "@/lib/quality/queries";
import { useDebouncedValue } from "@/lib/useDebouncedValue";
import { Button } from "./Button";
import { FormError } from "./FormError";
import type { SuggestionItem } from "./SuggestionList";
import { TextField } from "./TextField";

const DEBOUNCE_MS = 250;
const MAX_HITS = 8;

export interface StrongsKeyPickerProps {
  label: string;
  /** The picked entry; null shows the search field. */
  value: StrongsKeyValue | null;
  /** Lexicon letters of the expected language (`G`, `H`); hits of another language are shown dimmed. */
  languages?: readonly ("G" | "H")[];
  /** A key that cannot be picked (the word itself). */
  excludeKey?: string;
  onChange: (value: StrongsKeyValue | null) => void;
  invalid?: boolean;
  /**
   * `public`: search and lookup of the public study tools (grammar lemmas, Strong's summary) for users who are no
   * maintainers. Default: the maintainer endpoints.
   */
  source?: "maintainer" | "public";
  /**
   * Several entries: the keys already chosen. The list then stays open after a pick, marks them, and picking a marked
   * one calls `onUnpick`; `value` stays null.
   */
  picked?: readonly string[];
  onUnpick?: (key: string) => void;
}

/** A lexicon entry by its key; rejects with 404 when there is none. */
const lookup = async (source: "maintainer" | "public", key: string): Promise<StrongsKeyValue> => {
  const entry =
    source === "public"
      ? await bibleApi.strongsSummary(key)
      : await compositionReviewApi.entry(key).then((e) => ({ ...e, strongs: e.key }));
  return {
    strongs: entry.strongs,
    lemma: entry.lemma,
    transliteration: entry.transliteration,
    gloss: entry.gloss,
  };
};

interface Hit {
  strongs: string;
  label: string;
  detail: string;
  count?: number;
  dimmed: boolean;
}

/**
 * Search for a lexicon entry by Strong's key, lemma, transliteration or gloss (the data-quality original search,
 * the lemma search of the editor pages) on `TextField` + `SuggestionList`. A typed full key (`H1254A`) is offered
 * as its own entry. Every pick is resolved against the lexicon (`GET api/maintainer/composition/entries/{key}`), so
 * a number without its letter that the lexicon only knows with one (`H1254` vs. `H1254A`) is refused at once.
 * The default source is for maintainers only (roadmap 0034.13f); `source="public"` for every user (roadmap 0044.8f).
 */
export function StrongsKeyPicker({
  label,
  value,
  languages,
  excludeKey,
  onChange,
  invalid,
  source = "maintainer",
  picked,
  onUnpick,
}: StrongsKeyPickerProps) {
  const { t } = useTranslation();
  const [text, setText] = useState("");
  const [listOpen, setListOpen] = useState(false);
  const [active, setActive] = useState(-1);
  const [checking, setChecking] = useState(false);
  const [error, setError] = useState("");
  const debounced = useDebouncedValue(text.trim(), DEBOUNCE_MS);
  const isPublic = source === "public";
  const maintainerSearch = useOriginalSearch(debounced, value === null && !isPublic);
  const publicSearch = useQuery({
    queryKey: ["strongsKeyPicker", debounced],
    queryFn: ({ signal }) => grammarApi.search(debounced, "all", signal),
    enabled: isPublic && value === null && debounced.length > 0,
  });
  const search = isPublic ? publicSearch : maintainerSearch;

  if (value) {
    return (
      <div className="grid gap-1">
        <span className="text-sm font-medium">{label}</span>
        <div
          className="flex flex-wrap items-baseline gap-x-2 gap-y-1"
          data-testid="strongs-key-picked"
        >
          <Link
            to={`/bible/strongs/${encodeURIComponent(value.strongs)}`}
            className="text-accent underline"
          >
            <span className="font-medium">{value.strongs}</span>
            {value.lemma ? <span className="font-original"> {value.lemma}</span> : null}
          </Link>
          {value.transliteration ? <i>{value.transliteration}</i> : null}
          {value.gloss ? (
            <span className="text-fg-muted">
              – <span lang="en">{value.gloss}</span>
            </span>
          ) : null}
          <Button size="sm" variant="ghost" onClick={() => onChange(null)}>
            {t("composition.picker.change")}
          </Button>
        </div>
      </div>
    );
  }

  const typedKey = normalizeStrongsKey(text);
  // a lemma with several parts of speech is listed once
  const candidates = isPublic
    ? [...new Map((publicSearch.data ?? []).map((h) => [h.strongs, h])).values()].map((h) => ({
        ...h,
        occurrences: h.count,
        lang: h.strongs.charAt(0) as "G" | "H",
      }))
    : (maintainerSearch.data?.candidates ?? []);
  const hits: Hit[] = candidates
    .filter((c) => c.strongs !== excludeKey)
    .slice(0, MAX_HITS)
    .map((c) => ({
      strongs: c.strongs,
      label: `${c.lemma} ${c.strongs}`,
      detail: [c.transliteration, c.gloss].filter(Boolean).join(" · "),
      count: c.occurrences,
      dimmed: languages !== undefined && !languages.includes(c.lang),
    }));
  if (typedKey && typedKey !== excludeKey && !hits.some((h) => h.strongs === typedKey)) {
    hits.unshift({
      strongs: typedKey,
      label: t("composition.picker.useKey", { key: typedKey }),
      detail: "",
      dimmed: false,
    });
  }
  const items: SuggestionItem[] = hits.map((h) => ({
    id: h.strongs,
    label: h.label,
    detail: h.detail || undefined,
    trailing: h.count,
    dimmed: h.dimmed,
    checked: picked?.includes(h.strongs),
  }));
  const open = listOpen && text.trim().length > 0 && (picked !== undefined || !checking);

  const pick = (index: number) => {
    const hit = hits[index];
    if (!hit) return;
    if (picked?.includes(hit.strongs)) {
      onUnpick?.(hit.strongs);
      return;
    }
    setChecking(true);
    setError("");
    lookup(source, hit.strongs).then(
      (entry) => {
        setChecking(false);
        if (picked === undefined) setText("");
        onChange(entry);
      },
      (err: unknown) => {
        setChecking(false);
        setError(
          err instanceof ApiError && err.status === 404
            ? t("composition.picker.notInLexicon", { key: hit.strongs })
            : describeApiErrors(err).join(" ") || t("composition.picker.failed"),
        );
      },
    );
  };

  return (
    <div className="grid gap-1">
      <TextField
        type="search"
        size="sm"
        label={label}
        value={text}
        invalid={invalid || error !== ""}
        required={false}
        autoComplete="off"
        placeholder={t("composition.picker.placeholder")}
        onChange={(next) => {
          setText(next);
          setListOpen(true);
          setActive(-1);
          setError("");
        }}
        suggestions={open ? items : undefined}
        suggestionsLabel={t("composition.picker.suggestions")}
        activeSuggestion={active}
        onActiveSuggestionChange={setActive}
        onSuggestionAccept={pick}
        onSuggestionsDismiss={() => setListOpen(false)}
      />
      {open && debounced && search.isSuccess && items.length === 0 ? (
        <p className="text-sm text-fg-muted">{t("composition.picker.none")}</p>
      ) : null}
      {checking ? (
        <p className="text-sm text-fg-muted">{t("composition.picker.checking")}</p>
      ) : null}
      <FormError message={error} />
    </div>
  );
}
