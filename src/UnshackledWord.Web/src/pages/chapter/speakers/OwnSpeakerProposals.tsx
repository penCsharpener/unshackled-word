import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { StatusBadge } from "@/components/StatusBadge";
import { useAuth } from "@/lib/auth/AuthContext";
import { bibleApi } from "@/lib/bible/api";
import { speakerKeys } from "@/lib/bible/speakers";
import type { ChapterRef, MySpeakerProposalsResponse, SpeakerProposal } from "@/lib/bible/types";

/**
 * The caller's own suggestions of a chapter (roadmap 0041.7f). Mounted only for signed-in users without a write role,
 * so nobody else asks for them. `select` keeps a subscriber from rendering unless its own part changes.
 */
function useOwnProposals<T>(chapter: ChapterRef, select: (data: MySpeakerProposalsResponse) => T) {
  const userId = useAuth().user?.userId;
  return useQuery({
    queryKey: speakerKeys.mine(userId, chapter.bookId, chapter.chapter),
    queryFn: ({ signal }) => bibleApi.mySpeakerProposals(chapter.bookId, chapter.chapter, signal),
    staleTime: 0,
    select,
  }).data;
}

const covers = (p: SpeakerProposal, from: number, to: number) =>
  p.from.verse <= to && p.to.verse >= from;

/** "Vorschlag offen" after a verse of a pending suggestion. */
export function OwnSpeakerPending({ chapter, verse }: { chapter: ChapterRef; verse: number }) {
  const { t } = useTranslation();
  const pending = useOwnProposals(chapter, (data) =>
    data.proposals.some((p) => p.state === "pending" && covers(p, verse, verse)),
  );
  if (!pending) return null;
  return (
    <span className="ms-2 align-middle font-sans">
      <StatusBadge tone="info">{t("bible.speakers.edit.pending")}</StatusBadge>
    </span>
  );
}

const rangeKey = ({ from, to }: SpeakerProposal) =>
  [from.verse, from.position, from.occurrence, to.verse, to.position, to.occurrence].join(":");

/** Of every range the newest suggestion, if it is pending or rejected (the list comes newest first). */
function current(proposals: readonly SpeakerProposal[]) {
  const newest = new Map<string, SpeakerProposal>();
  for (const proposal of proposals) {
    const key = rangeKey(proposal);
    if (!newest.has(key)) newest.set(key, proposal);
  }
  return [...newest.values()].filter((p) => p.state === "pending" || p.state === "rejected");
}

export interface OwnSpeakerProposalsProps {
  chapter: ChapterRef;
  /** The verses the editor shows. */
  from: number;
  to: number;
}

/** In the editor: the own suggestions of the shown verses, with the reason of a rejection. */
export function OwnSpeakerProposals({ chapter, from, to }: OwnSpeakerProposalsProps) {
  const { t, i18n } = useTranslation();
  const data = useOwnProposals(chapter, (d) => d);
  const shown = data ? current(data.proposals).filter((p) => covers(p, from, to)) : [];
  if (shown.length === 0) return null;
  const nameOf = (proposal: SpeakerProposal) => {
    if (proposal.reset) return t("bible.speakers.edit.wantedReset");
    if (proposal.narrator) return t("bible.speakers.edit.narrator");
    const speaker = data?.speakers.find((s) => s.id === proposal.speakerId);
    if (!speaker) return "";
    return i18n.language.startsWith("de") ? speaker.nameDe : speaker.nameEn;
  };
  return (
    <ul aria-label={t("bible.speakers.edit.own")} className="flex flex-col gap-1 px-3 py-2 text-sm">
      {shown.map((p) => (
        <li key={p.id} className="flex flex-wrap items-baseline gap-x-2 gap-y-1">
          <StatusBadge tone={p.state === "pending" ? "info" : "warning"}>
            {t(`bible.speakers.edit.${p.state === "pending" ? "pending" : "rejected"}`)}
          </StatusBadge>
          <span>
            {t("bible.speakers.edit.ownRange", {
              verses: p.from.verse === p.to.verse ? p.from.verse : `${p.from.verse}–${p.to.verse}`,
              speaker: nameOf(p),
            })}
          </span>
          {p.reason && (
            <span className="break-words">
              {t("bible.speakers.edit.reason", { reason: p.reason })}
            </span>
          )}
        </li>
      ))}
    </ul>
  );
}
