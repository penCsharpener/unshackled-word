import { keepPreviousData, useQuery, useQueryClient } from "@tanstack/react-query";
import { memo, type ReactNode, useEffect, useId, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useCoarsePointer } from "@/lib/useCoarsePointer";
import { useDebouncedValue } from "@/lib/useDebouncedValue";
import { Button } from "./Button";
import { FormError } from "./FormError";
import { Icon } from "./Icon";
import type { SuggestionItem } from "./SuggestionList";
import { TextField } from "./TextField";

const DEBOUNCE_MS = 250;
/** The on-screen keyboard has opened by then. */
const KEYBOARD_MS = 300;

export interface PickerEntry {
  id: number;
  label: string;
  /** Muted second part, e.g. the place of a publisher. */
  detail?: string;
  /** Right-aligned in the list only, e.g. a count. */
  trailing?: string;
}

/** What the small form of a new entry gets. */
export interface PickerCreateProps {
  /** What was typed into the search. */
  text: string;
  /** The entry is saved: pick it. */
  onCreated: (entry: PickerEntry) => void;
  onCancel: () => void;
}

export interface PickerCreate {
  /** The last entry of the list. */
  label: (text: string) => string;
  render: (props: PickerCreateProps) => ReactNode;
}

export interface CreatablePickerProps {
  label: string;
  picked: readonly PickerEntry[];
  onChange: (picked: PickerEntry[]) => void;
  /** Names the search in the query cache. */
  searchKey: string;
  search: (query: string, signal?: AbortSignal) => Promise<PickerEntry[]>;
  /** Several entries with remove and reorder; default is one. */
  multiple?: boolean;
  /** False where the order of the entries means nothing: no "move up". */
  sortable?: boolean;
  /** Most entries of a `multiple` picker. */
  max?: number;
  placeholder?: string;
  error?: string;
  /** Offers to create an entry. Keep it and `search` stable, the picker is memoized. */
  create?: PickerCreate;
  /** On touch screens: targets of at least 44 px, and the field moves to the top so that the list fits above the keyboard. */
  touch?: boolean;
}

/** Where the focus goes after the entries changed. */
type Focus = { target: "input" } | { target: "change" } | { target: "entry"; id: number };

/**
 * Searchable dropdown on `TextField` + `SuggestionList` for one or several entries of a server search. The last option
 * creates a new entry; its small form stands below the field (`data-create-open` while it does).
 */
export const CreatablePicker = memo(function CreatablePicker({
  label,
  picked,
  onChange,
  searchKey,
  search,
  multiple = false,
  sortable = true,
  max,
  placeholder,
  error = "",
  create,
  touch = false,
}: CreatablePickerProps) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const labelId = useId();
  const errorId = useId();
  const root = useRef<HTMLDivElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const focus = useRef<Focus | null>(null);
  // a focus set by the picker itself does not open the list
  const quiet = useRef(false);
  const [text, setText] = useState("");
  const [open, setOpen] = useState(false);
  const [active, setActive] = useState(0);
  const [creating, setCreating] = useState<string | null>(null);

  const lift = useCoarsePointer() && touch && open;
  useEffect(() => {
    if (!lift) return;
    const timer = setTimeout(
      () => input.current?.scrollIntoView?.({ block: "start" }),
      KEYBOARD_MS,
    );
    return () => clearTimeout(timer);
  }, [lift]);

  const typed = text.trim();
  const debounced = useDebouncedValue(typed, DEBOUNCE_MS);
  const query = useQuery({
    queryKey: ["picker", searchKey, debounced],
    queryFn: ({ signal }) => search(debounced, signal),
    enabled: open,
    placeholderData: keepPreviousData,
  });
  // while the hits belong to an older text, Enter takes none of them
  const settled = debounced === typed && !query.isFetching;

  const target = touch ? "pointer-coarse:min-h-11 pointer-coarse:min-w-11" : "";
  const showInput = multiple ? max === undefined || picked.length < max : picked.length === 0;
  const hits = (query.data ?? []).filter((hit) => !picked.some((entry) => entry.id === hit.id));
  const items: SuggestionItem[] = hits.map((hit) => ({
    id: String(hit.id),
    label: hit.label,
    detail: hit.detail,
    trailing: hit.trailing,
  }));
  if (create) {
    items.push({
      id: "create",
      label: <span className="font-medium text-accent">+ {create.label(typed)}</span>,
    });
  }

  useEffect(() => {
    const wanted = focus.current;
    if (!wanted) return;
    focus.current = null;
    if (wanted.target === "input") {
      quiet.current = true;
      input.current?.focus();
      quiet.current = false;
      return;
    }
    const row =
      wanted.target === "entry"
        ? root.current?.querySelector(`[data-entry="${wanted.id}"]`)
        : root.current;
    const button =
      wanted.target === "entry"
        ? (row?.querySelector<HTMLButtonElement>('[data-action="up"]:not(:disabled)') ??
          row?.querySelector<HTMLButtonElement>('[data-action="remove"]'))
        : row?.querySelector<HTMLButtonElement>('[data-action="change"]');
    button?.focus();
  });

  const add = (entry: PickerEntry) => {
    if (!multiple) onChange([entry]);
    else if (!picked.some((other) => other.id === entry.id)) onChange([...picked, entry]);
    setText("");
    setOpen(false);
    setActive(0);
    setCreating(null);
    focus.current = { target: multiple ? "input" : "change" };
  };

  const accept = (index: number) => {
    const hit = hits[index];
    if (hit) {
      add(hit);
      return;
    }
    setCreating(typed);
    setOpen(false);
  };

  const remove = (id: number) => {
    onChange(picked.filter((entry) => entry.id !== id));
    focus.current = { target: "input" };
  };

  const moveUp = (id: number) => {
    const index = picked.findIndex((entry) => entry.id === id);
    const next = picked.filter((entry) => entry.id !== id);
    next.splice(index - 1, 0, ...picked.filter((entry) => entry.id === id));
    onChange(next);
    focus.current = { target: "entry", id };
  };

  const created = (entry: PickerEntry) => {
    void queryClient.invalidateQueries({ queryKey: ["picker", searchKey] });
    add(entry);
  };
  const cancel = () => {
    setCreating(null);
    focus.current = { target: showInput ? "input" : "change" };
  };

  return (
    // biome-ignore lint/a11y/useSemanticElements: a fieldset would put its legend into the border
    <div ref={root} role="group" aria-labelledby={labelId} className="flex flex-col gap-1">
      <span id={labelId} className="text-sm font-medium">
        {label}
      </span>
      {picked.length > 0 && (
        <ol className="flex flex-col gap-1">
          {picked.map((entry, index) => (
            <li
              key={entry.id}
              data-entry={entry.id}
              className="flex items-center gap-1 rounded-md border border-border bg-surface ps-3"
            >
              <span className="min-w-0 flex-1 break-words py-1 text-sm">
                {entry.label}
                {entry.detail ? <span className="ms-2 text-fg-muted">{entry.detail}</span> : null}
              </span>
              {multiple && sortable && picked.length > 1 && (
                <Button
                  variant="ghost"
                  size="sm"
                  className={target}
                  data-action="up"
                  disabled={index === 0}
                  aria-label={t("picker.moveUp", { name: entry.label })}
                  title={t("picker.moveUp", { name: entry.label })}
                  onClick={() => moveUp(entry.id)}
                >
                  <Icon name="up" />
                </Button>
              )}
              {multiple ? (
                <Button
                  variant="ghost"
                  size="sm"
                  className={target}
                  data-action="remove"
                  aria-label={t("picker.remove", { name: entry.label })}
                  title={t("picker.remove", { name: entry.label })}
                  onClick={() => remove(entry.id)}
                >
                  <Icon name="close" />
                </Button>
              ) : (
                <Button
                  variant="ghost"
                  size="sm"
                  className={target}
                  data-action="change"
                  data-invalid={error ? true : undefined}
                  aria-label={t("picker.changeName", { name: entry.label })}
                  onClick={() => remove(entry.id)}
                >
                  {t("picker.change")}
                </Button>
              )}
            </li>
          ))}
        </ol>
      )}
      {showInput && (
        <TextField
          inputRef={input}
          label={label}
          labelHidden
          required={false}
          autoComplete="off"
          className="w-full scroll-mt-20"
          touch={touch}
          placeholder={placeholder}
          value={text}
          invalid={!!error}
          aria-describedby={error ? errorId : undefined}
          onChange={(next) => {
            setText(next);
            setOpen(true);
            setActive(0);
          }}
          onFocus={() => {
            if (!quiet.current) setOpen(true);
          }}
          onClick={() => setOpen(true)}
          onBlur={() => setOpen(false)}
          onKeyDown={(event) => {
            if (event.key === "ArrowDown" || event.key === "ArrowUp") {
              event.preventDefault();
              setOpen(true);
            } else if (event.key === "Enter") {
              // never submits the surrounding form
              event.preventDefault();
              setOpen(true);
            }
          }}
          tabAccepts={false}
          suggestions={open ? items : []}
          suggestionsLabel={t("picker.suggestions", { label })}
          activeSuggestion={settled ? Math.min(active, items.length - 1) : -1}
          onActiveSuggestionChange={setActive}
          onSuggestionAccept={accept}
          onSuggestionsDismiss={() => setOpen(false)}
        />
      )}
      {open && settled && query.isSuccess && hits.length === 0 && (
        <p className="text-sm text-fg-muted" aria-live="polite">
          {t("picker.none")}
        </p>
      )}
      <FormError message={open && query.isError ? t("picker.failed") : ""} />
      <div id={errorId}>
        <FormError message={error} />
      </div>
      {create && creating !== null && (
        <div data-create-open>
          {create.render({ text: creating, onCreated: created, onCancel: cancel })}
        </div>
      )}
    </div>
  );
});
