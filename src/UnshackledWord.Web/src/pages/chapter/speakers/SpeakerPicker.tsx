import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { type FormEvent, type KeyboardEvent, useEffect, useId, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { SpeakerName } from "@/components/SpeakerName";
import { TextField } from "@/components/TextField";
import { bibleApi } from "@/lib/bible/api";
import { assignSpeakerColors } from "@/lib/bible/speakerColors";
import type { Speaker } from "@/lib/bible/types";
import { useDebouncedValue } from "@/lib/useDebouncedValue";

/** A speaker, or nobody. */
export type SpeakerChoice = Speaker | "narrator";

export interface SpeakerPickerProps {
  /** The speakers of the passage, offered directly after "Erzähler". */
  speakers: readonly Speaker[];
  value: SpeakerChoice | undefined;
  onChange: (value: SpeakerChoice) => void;
  /** Offers "Neu anlegen …" (Admin/Maintainer). */
  canCreate: boolean;
  /** The colours the chapter of `speakers` gives them; off when they come from several chapters. */
  colored?: boolean;
}

const SEARCH_DELAY = 250;
const CHIP = "aria-checked:border-accent aria-checked:bg-mark-same";
const STEPS: Record<string, number> = {
  ArrowRight: 1,
  ArrowDown: 1,
  ArrowLeft: -1,
  ArrowUp: -1,
};

/** Who speaks (roadmap 0041.6f): a radio group of chips, a search over all speakers and, for maintainers, a new one. */
export function SpeakerPicker({
  speakers,
  value,
  onChange,
  canCreate,
  colored = true,
}: SpeakerPickerProps) {
  const { t, i18n } = useTranslation();
  const german = i18n.language.startsWith("de");
  const nameOf = (speaker: Speaker) => (german ? speaker.nameDe : speaker.nameEn);
  const id = useId();
  const queryClient = useQueryClient();
  const groupRef = useRef<HTMLDivElement>(null);
  const searchRef = useRef<HTMLInputElement>(null);
  const nameRef = useRef<HTMLInputElement>(null);
  const [query, setQuery] = useState("");
  const [active, setActive] = useState(-1);
  const [names, setNames] = useState<{ de: string; en: string }>();

  const chosen = value !== undefined && value !== "narrator" ? value : undefined;
  const listed =
    chosen && !speakers.some((s) => s.id === chosen.id) ? [...speakers, chosen] : speakers;
  const colors = assignSpeakerColors(listed);
  const options: SpeakerChoice[] = ["narrator", ...listed];
  const checked = options.findIndex((o) =>
    o === "narrator" ? value === o : chosen !== undefined && o.id === chosen.id,
  );

  const term = query.trim();
  const debounced = useDebouncedValue(term, SEARCH_DELAY);
  const search = useQuery({
    queryKey: ["speakers", "search", debounced],
    queryFn: ({ signal }) => bibleApi.searchSpeakers(debounced, signal),
    enabled: debounced !== "",
  });
  const settled = term !== "" && term === debounced && search.data !== undefined;
  const hits = settled ? (search.data?.speakers ?? []) : [];

  const create = useMutation({
    mutationFn: ({ de, en }: { de: string; en: string }) =>
      bibleApi.createSpeaker(de.trim(), en.trim()),
    onSuccess: (speaker) => {
      void queryClient.invalidateQueries({ queryKey: ["speakers", "search"] });
      setNames(undefined);
      setQuery("");
      onChange(speaker);
      focusChecked.current = true;
    },
  });
  const focusChecked = useRef(false);
  useEffect(() => {
    if (!focusChecked.current) return;
    focusChecked.current = false;
    groupRef.current?.querySelector<HTMLElement>('[aria-checked="true"]')?.focus();
  });
  const creating = names !== undefined;
  useEffect(() => {
    if (creating) nameRef.current?.focus();
  }, [creating]);

  function arrow(event: KeyboardEvent<HTMLDivElement>) {
    const step = STEPS[event.key];
    if (!step) return;
    event.preventDefault();
    const next = (Math.max(checked, 0) + step + options.length) % options.length;
    const option = options[next];
    if (option === undefined) return;
    onChange(option);
    groupRef.current?.querySelectorAll<HTMLElement>('[role="radio"]')[next]?.focus();
  }

  function accept(index: number) {
    const hit = hits[index];
    if (!hit) return;
    onChange(hit);
    setQuery("");
    setActive(-1);
  }

  function submit(event: FormEvent) {
    event.preventDefault();
    if (names?.de.trim() && names.en.trim() && !create.isPending) create.mutate(names);
  }

  return (
    <div className="flex flex-col gap-2">
      <p id={id} className="text-sm font-medium">
        {t("bible.speakers.edit.who")}
      </p>
      <div
        ref={groupRef}
        role="radiogroup"
        aria-labelledby={id}
        className="flex flex-wrap gap-2"
        onKeyDown={arrow}
      >
        {options.map((option, index) => (
          <Button
            key={option === "narrator" ? option : option.id}
            size="sm"
            role="radio"
            aria-checked={index === checked}
            tabIndex={index === Math.max(checked, 0) ? 0 : -1}
            className={CHIP}
            onClick={() => onChange(option)}
          >
            {option === "narrator" ? (
              t("bible.speakers.edit.narrator")
            ) : (
              <SpeakerName
                name={nameOf(option)}
                color={colored ? colors.get(option.id) : undefined}
              />
            )}
          </Button>
        ))}
      </div>
      <div className="w-full max-w-popover">
        <TextField
          label={t("bible.speakers.edit.other")}
          type="search"
          size="sm"
          required={false}
          autoComplete="off"
          className="w-full"
          inputRef={searchRef}
          value={query}
          onChange={(next) => {
            setQuery(next);
            setActive(-1);
          }}
          suggestions={hits.map((s) => ({
            id: s.key,
            label: nameOf(s),
            detail: german ? s.nameEn : s.nameDe,
          }))}
          activeSuggestion={active}
          onActiveSuggestionChange={setActive}
          onSuggestionAccept={accept}
          onSuggestionsDismiss={() => setQuery("")}
        />
      </div>
      <p role="status" className="text-sm text-fg-muted empty:hidden">
        {settled && hits.length === 0 ? t("bible.speakers.edit.notFound") : ""}
      </p>
      <FormError message={search.isError ? t("bible.speakers.edit.searchFailed") : ""} />
      {canCreate && !names && (
        <div>
          <Button
            variant="ghost"
            size="sm"
            onClick={() => {
              create.reset();
              setNames({ de: german ? term : "", en: german ? "" : term });
              setQuery("");
            }}
          >
            {t("bible.speakers.edit.create")}
          </Button>
        </div>
      )}
      {canCreate && names && (
        <form className="flex flex-wrap items-end gap-2" onSubmit={submit}>
          <TextField
            label={t("bible.speakers.edit.nameDe")}
            size="sm"
            maxLength={120}
            inputRef={nameRef}
            value={names.de}
            onChange={(de) => setNames({ ...names, de })}
          />
          <TextField
            label={t("bible.speakers.edit.nameEn")}
            size="sm"
            maxLength={120}
            value={names.en}
            onChange={(en) => setNames({ ...names, en })}
          />
          <Button type="submit" variant="secondary" size="sm">
            {t("bible.speakers.edit.createSubmit")}
          </Button>
          <Button
            variant="ghost"
            size="sm"
            onClick={() => {
              setNames(undefined);
              searchRef.current?.focus();
            }}
          >
            {t("bible.speakers.edit.cancel")}
          </Button>
          <FormError message={create.isError ? t("bible.speakers.edit.createFailed") : ""} />
        </form>
      )}
    </div>
  );
}
