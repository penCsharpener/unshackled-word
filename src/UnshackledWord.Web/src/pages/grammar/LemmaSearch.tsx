import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import type { SuggestionItem } from "@/components/SuggestionList";
import { TextField } from "@/components/TextField";
import { useGrammarSearch } from "@/lib/grammar/queries";
import type { GrammarLanguageFilter } from "@/lib/grammar/types";
import { useDebouncedValue } from "@/lib/useDebouncedValue";

const DEBOUNCE_MS = 250;
const LANGUAGES: GrammarLanguageFilter[] = ["all", "grc", "hbo", "arc"];

/** Route of the paradigm page of a lemma group; the key holds spaces and Greek or Hebrew letters. */
export const grammarPath = (lemmaKey: string) => `/grammar/${encodeURIComponent(lemmaKey)}`;

/**
 * Search field of `/grammar` with the language chips (roadmap 0037.2f). Owns the typed text, the chosen language and
 * the suggestion state; picking a hit navigates to the lemma page.
 */
export function LemmaSearch() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const [text, setText] = useState("");
  const [language, setLanguage] = useState<GrammarLanguageFilter>("all");
  const [listOpen, setListOpen] = useState(false);
  const [active, setActive] = useState(-1);
  const debounced = useDebouncedValue(text.trim(), DEBOUNCE_MS);
  const search = useGrammarSearch(debounced, language);

  const hits = search.data ?? [];
  const items: SuggestionItem[] = hits.map((hit) => ({
    id: hit.lemmaKey,
    label: (
      <span>
        <span lang={hit.language} className="font-original">
          {hit.lemma}
        </span>{" "}
        ({hit.strongs})
      </span>
    ),
    detail: [hit.transliteration, hit.gloss].filter(Boolean).join(" · ") || undefined,
    trailing: hit.count,
  }));
  const open = listOpen && text.trim().length > 0;

  const pick = (index: number) => {
    const hit = hits[index];
    if (!hit) return;
    setText("");
    setListOpen(false);
    setActive(-1);
    void navigate(grammarPath(hit.lemmaKey));
  };

  return (
    <div className="grid gap-3">
      <div className="max-w-2xl">
        <TextField
          type="search"
          label={t("grammar.search.label")}
          labelHidden
          value={text}
          required={false}
          autoComplete="off"
          placeholder={t("grammar.search.placeholder")}
          onChange={(next) => {
            setText(next);
            setListOpen(true);
            setActive(-1);
          }}
          suggestions={open ? items : undefined}
          suggestionsLabel={t("grammar.search.suggestions")}
          activeSuggestion={active}
          onActiveSuggestionChange={setActive}
          onSuggestionAccept={pick}
          onSuggestionsDismiss={() => setListOpen(false)}
        />
      </div>
      {/* biome-ignore lint/a11y/useSemanticElements: a labelled group of toggle buttons */}
      <div role="group" aria-label={t("grammar.search.languages")} className="flex flex-wrap gap-2">
        {LANGUAGES.map((value) => (
          <Button
            key={value}
            size="sm"
            className="rounded-full"
            aria-pressed={language === value}
            onClick={() => {
              setLanguage(value);
              setActive(-1);
            }}
          >
            {t(`grammar.languages.${value}`)}
          </Button>
        ))}
      </div>
      {open && debounced && search.isSuccess && items.length === 0 ? (
        <p className="text-sm text-fg-muted">{t("grammar.search.none")}</p>
      ) : null}
      {open && search.isError ? <FormError message={t("grammar.search.failed")} /> : null}
    </div>
  );
}
