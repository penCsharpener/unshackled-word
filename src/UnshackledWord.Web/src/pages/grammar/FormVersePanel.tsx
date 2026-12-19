import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { Pagination } from "@/components/Pagination";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import { bookAbbreviation, chapterPath } from "@/lib/bible/books";
import { useBibleStructure } from "@/lib/bible/queries";
import type {
  LxxStrongsOccurrence,
  StrongsOccurrence,
  StrongsOccurrenceToken,
} from "@/lib/bible/types";
import type { FormContext } from "@/lib/grammar/paradigm";
import { useGrammarOccurrences } from "@/lib/grammar/queries";
import { AddedFormBody } from "./AddedFormBody";

const words = (tokens: StrongsOccurrenceToken[]) => tokens.map((token) => token.text).join(" ");

/** One LXX hit of an LXX form: Rahlfs label, status, the Greek verse; maintainers open proposed ones in the LXX review. */
function LxxHit({ item, maintainer }: { item: LxxStrongsOccurrence; maintainer: boolean }) {
  const { t } = useTranslation();
  const proposed = item.status === "proposed";
  const elb = item.elb;
  return (
    <li className="grid gap-1 border-b border-border py-2">
      <p className="flex flex-wrap items-center gap-2 text-sm">
        {elb ? (
          <Link
            to={`/bible/${elb.bibleBookId}/${elb.chapter}#v${elb.verse}`}
            aria-label={t("grammar.panel.openInReader", { reference: item.ref })}
            className="font-medium text-accent underline"
          >
            {item.ref}
          </Link>
        ) : (
          <span className="font-medium text-fg-muted">{item.ref}</span>
        )}
        {proposed ? (
          <span className="rounded-sm border border-border px-1 text-xs text-fg-muted italic">
            {t("grammar.panel.proposed")}
          </span>
        ) : null}
        {proposed && maintainer ? (
          <Link
            to={`/edit/lxx/${item.bibleBookId}/${item.chapter}`}
            aria-label={t("grammar.panel.reviewLxxLabel", { reference: item.ref })}
            className="text-accent underline"
          >
            {t("grammar.panel.reviewLxx")}
          </Link>
        ) : null}
      </p>
      <p lang="grc" className={`font-original text-sm ${proposed ? "text-fg-muted italic" : ""}`}>
        {item.words.map((token, index) => (
          // biome-ignore lint/suspicious/noArrayIndexKey: tokens are positional and can repeat
          <span key={index}>
            {index > 0 ? " " : ""}
            {token.matched ? (
              <mark className="rounded-sm bg-mark-same px-1 font-semibold text-fg">
                {token.text}
              </mark>
            ) : (
              token.text
            )}
          </span>
        ))}
      </p>
    </li>
  );
}

function Hit({
  item,
  reference,
  hebrew,
}: {
  item: StrongsOccurrence;
  reference: string;
  hebrew: boolean;
}) {
  const { t } = useTranslation();
  return (
    <li className="grid gap-1 border-b border-border py-2">
      <Link
        to={`${chapterPath({ bookId: item.bibleBookId, chapter: item.chapter })}#v${item.verse}`}
        aria-label={t("grammar.panel.openInReader", { reference })}
        className="w-fit text-sm font-medium text-accent underline"
      >
        {reference}
      </Link>
      <p lang="de" className="text-sm">
        {item.before.length > 0 ? `${words(item.before)} ` : ""}
        {item.keyword.map((token, index) => (
          // biome-ignore lint/suspicious/noArrayIndexKey: tokens are positional and can repeat
          <span key={index}>
            {index > 0 ? " " : ""}
            {token.matched ? (
              <mark className="rounded-sm bg-mark-same px-1 font-semibold text-fg">
                {token.text}
              </mark>
            ) : (
              token.text
            )}
          </span>
        ))}
        {item.keywordSuffix ?? ""}
        {item.after.length > 0 ? ` ${words(item.after)}` : ""}
      </p>
      {item.original ? (
        <p
          lang={hebrew ? "hbo" : "grc"}
          dir={hebrew ? "rtl" : "ltr"}
          className="font-original text-sm text-fg-muted"
        >
          {item.original}
        </p>
      ) : null}
    </li>
  );
}

export interface FormVersePanelProps {
  lemmaKey: string;
  form: FormContext;
  /** 1-based page of the hits. */
  page: number;
  onPageChange: (page: number) => void;
  onClose: () => void;
  /** Language of the lemma (`grc`, `hbo`, `arc`) and its Strong's variants; only the panel of an added form (0037.6bf) uses them. */
  language?: string;
  variants?: string[];
}

/**
 * Verse panel of `/grammar/:lemmaKey` (roadmap 0037.4f): the hits of one form, 30 per page, each linked to its chapter.
 * A side panel from `lg`, a bottom sheet below; Escape and the close button call `onClose`. Open state lives in the URL.
 */
export function FormVersePanel({
  lemmaKey,
  form,
  page,
  onPageChange,
  onClose,
  language = "grc",
  variants = [],
}: FormVersePanelProps) {
  const { t, i18n } = useTranslation();
  const closeRef = useRef<HTMLButtonElement>(null);
  const structure = useBibleStructure();
  const { user } = useAuth();
  const maintainer = hasWriteRole(user);
  // A merged NT + LXX chip lists one corpus at a time (NT first); the toggle appears only then.
  const [merged, setMerged] = useState<"nt" | "lxx">("nt");
  const lxx = form.corpus === "lxx" || (form.corpus === "both" && merged === "lxx");
  const query = {
    ...form,
    corpus: form.corpus === "both" ? merged : form.corpus,
    status: lxx ? form.status : undefined,
  };
  // An added form is in no text: nothing to load, the panel says so instead of listing verses.
  const added = form.corpus === "added";
  const occurrences = useGrammarOccurrences(lemmaKey, added ? null : query, page);
  const data = occurrences.data;

  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (event.key === "Escape") onClose();
    };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, [onClose]);

  // biome-ignore lint/correctness/useExhaustiveDependencies: move the focus into the panel when another form opens
  useEffect(() => {
    closeRef.current?.focus();
  }, [form.code, form.formKey]);

  const hebrew = form.corpus === "ot" || (added && language !== "grc");
  const hits = lxx ? data?.lxxItems : data?.items;
  const referenceOf = (item: StrongsOccurrence) => {
    const book = structure.data?.find((b) => b.id === item.bibleBookId);
    return `${book ? bookAbbreviation(book, i18n.language) : item.bibleBookId} ${item.chapter},${item.verse}`;
  };

  return (
    <aside
      aria-label={t("grammar.panel.title")}
      className="fixed inset-x-0 bottom-0 z-40 flex h-3/4 flex-col rounded-t-lg border-t border-border bg-surface shadow-lg lg:inset-y-0 lg:end-0 lg:start-auto lg:h-auto lg:w-96 lg:rounded-none lg:border-s lg:border-t-0"
    >
      <header className="flex items-start justify-between gap-2 border-b border-border p-4">
        <div className="grid gap-1">
          <h2
            lang={hebrew ? "hbo" : "grc"}
            dir={hebrew ? "rtl" : "ltr"}
            className="font-original text-2xl"
          >
            {form.form}
          </h2>
          <p className="flex flex-wrap items-center gap-2 text-sm text-fg-muted">
            <span className="rounded-sm border border-border px-1 text-xs">{form.code}</span>
            <span>{form.label}</span>
          </p>
          {form.gloss ? (
            <p className="text-sm">
              {form.gloss}
              {form.glossProposed ? (
                <span
                  className="ms-1 rounded-sm border border-border px-1 align-middle text-xs text-fg-muted"
                  title={t("grammar.paradigm.chip.aiGlossTip")}
                >
                  {t("grammar.paradigm.chip.aiGloss")}
                </span>
              ) : null}
            </p>
          ) : null}
          {added ? null : (
            <p className="text-sm">
              {t("grammar.panel.count", { count: data?.totalItems ?? form.occurrences })}
            </p>
          )}
          {form.corpus === "both" ? (
            // biome-ignore lint/a11y/useSemanticElements: a labelled group of toggle buttons
            <div
              role="group"
              aria-label={t("grammar.paradigm.corpus.label")}
              className="flex gap-1"
            >
              {(["nt", "lxx"] as const).map((choice) => (
                <Button
                  key={choice}
                  size="sm"
                  aria-pressed={merged === choice}
                  onClick={() => {
                    setMerged(choice);
                    onPageChange(1);
                  }}
                >
                  {t(`grammar.paradigm.corpus.${choice}`)}
                </Button>
              ))}
            </div>
          ) : null}
        </div>
        <Button
          ref={closeRef}
          variant="ghost"
          size="sm"
          aria-label={t("grammar.panel.close")}
          onClick={onClose}
          className="self-start"
        >
          ×
        </Button>
      </header>
      <div className="grid min-h-0 flex-1 content-start gap-3 overflow-y-auto p-4">
        {added ? (
          <AddedFormBody
            lemmaKey={lemmaKey}
            language={language}
            variants={variants}
            form={form}
            onClose={onClose}
          />
        ) : null}
        {occurrences.isError ? <FormError message={t("grammar.panel.loadFailed")} /> : null}
        {data && (hits?.length ?? 0) === 0 ? (
          <EmptyState>{t("grammar.panel.empty")}</EmptyState>
        ) : null}
        {data && !lxx && data.items.length > 0 ? (
          <ul>
            {data.items.map((item) => (
              <Hit
                key={`${item.bibleBookId}-${item.chapter}-${item.verse}-${item.original}`}
                item={item}
                reference={referenceOf(item)}
                hebrew={hebrew}
              />
            ))}
          </ul>
        ) : null}
        {data && lxx && (data.lxxItems?.length ?? 0) > 0 ? (
          <ul>
            {data.lxxItems?.map((item) => (
              <LxxHit key={`${item.lxxWordId}`} item={item} maintainer={maintainer} />
            ))}
          </ul>
        ) : null}
        {data ? (
          <Pagination
            page={data.page}
            pageCount={data.totalPages}
            onPageChange={onPageChange}
            label={t("grammar.panel.pagination")}
          />
        ) : null}
      </div>
    </aside>
  );
}
