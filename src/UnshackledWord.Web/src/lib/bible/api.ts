import { api } from "@/lib/api";
import type {
  AcceptTskProposalResponse,
  AddTskCurationRequest,
  DeleteAddedTskCurationRequest,
  DeleteTskWordLinkRequest,
  GetBibleStructureResponse,
  GetBookTextResponse,
  GetChapterCrossReferencesResponse,
  GetChapterOriginalsResponse,
  GetChapterTextResponse,
  GetGreekEditionsResponse,
  GetLxxChapterResponse,
  GetLxxWordResponse,
  GetPassageTextResponse,
  GetPlacesChapterResponse,
  GetReaderStatusResponse,
  GetSimilarVersesResponse,
  GetSpeakerChapterResponse,
  GetStrongsEquivalentsResponse,
  GetStrongsOccurrencesResponse,
  GetStrongsSummaryResponse,
  GetSyntaxChapterResponse,
  GetVerseCrossReferenceTextsResponse,
  GetVerseMappingResponse,
  GetWordDetailResponse,
  GetWordStatsResponse,
  GetWordsOfChapterResponse,
  MySpeakerProposalsResponse,
  MyTskProposalsResponse,
  OpenSpeakersResponse,
  OriginalsLookupOptions,
  OriginalsLookupResponse,
  OriginalText,
  ParseReferenceResponse,
  SaveSpeakerTagsRequest,
  SaveTskCurationRequest,
  SaveTskWordLinkRequest,
  SearchSpeakersResponse,
  SearchVersesOptions,
  SearchVersesResponse,
  SourceWordsResponse,
  Speaker,
  SpeakerProposal,
  SpeakerProposalPreview,
  SpeakerProposalReviewList,
  SpeakerSuggestionAnswer,
  SpeakerTagRange,
  StrongsOccurrenceFilters,
  TskCurationResponse,
  TskProposal,
  TskProposalSubmitted,
  TskProposalsSubmitted,
  TskReviewProposalsResponse,
  TskWordLinkResponse,
  VerseMappingLink,
  VerseSimilarVerses,
  WordStatsTestament,
} from "./types";

/** The unrevised Elb1871 level; sent without a `level` parameter. */
/** Default reader level (position of Elb1871 / Elberfelder 2027); omitted from the query. */
export const BASE_LEVEL = 200;
/** Pseudo level: only the unrevised Elb1871 text, no variant. */
export const ELB1871_ONLY_LEVEL = 0;
const levelQuery = (level: number) => (level === BASE_LEVEL ? "" : `?level=${level}`);

const verseMappingPath = (bookId: number, chapter: number, verse: number) =>
  `/elberfelder/verseMapping/bookId/${bookId}/chapterId/${chapter}/verseId/${verse}`;

export const bibleApi = {
  readerStatus: (signal?: AbortSignal) =>
    api.get<GetReaderStatusResponse>("/meta-bible/status", signal),
  structure: (signal?: AbortSignal) =>
    api.get<GetBibleStructureResponse>("/meta-bible/structure", signal),
  chapterText: (bookId: number, chapter: number, level = BASE_LEVEL, signal?: AbortSignal) =>
    api.get<GetChapterTextResponse>(
      `/elberfelder/chapterText/bookId/${bookId}/chapterId/${chapter}${levelQuery(level)}`,
      signal,
    ),
  bookText: (bookId: number, level = BASE_LEVEL, signal?: AbortSignal) =>
    api.get<GetBookTextResponse>(`/elberfelder/bookText/${bookId}${levelQuery(level)}`, signal),
  /** `form` only matters for the LXX of Daniel. */
  originalText: (
    bookId: number,
    text: OriginalText["text"],
    form: "og" | "th" | undefined,
    signal?: AbortSignal,
  ) =>
    api.get<OriginalText>(
      `/originalText/${bookId}?text=${text}${form ? `&form=${form}` : ""}`,
      signal,
    ),
  speakerChapter: (bookId: number, chapter: number, level: number, signal?: AbortSignal) =>
    api.get<GetSpeakerChapterResponse>(
      `/speakers/chapter/${bookId}/${chapter}?level=${level}`,
      signal,
    ),
  chapterPlaces: (bookId: number, chapter: number, signal?: AbortSignal) =>
    api.get<GetPlacesChapterResponse>(`/places/chapter/${bookId}/${chapter}`, signal),
  /** Maintainer: sets the speaker of a range; with `dryRun` nothing is written and the answer is the preview. */
  saveSpeakerTags: (body: SaveSpeakerTagsRequest, dryRun = false, signal?: AbortSignal) =>
    api.put<GetSpeakerChapterResponse>(
      `/speakers/tags${dryRun ? "?dryRun=true" : ""}`,
      body,
      signal,
    ),
  /** Maintainer: restores the source for a range. */
  resetSpeakerTags: (body: SpeakerTagRange) =>
    api.delete<GetSpeakerChapterResponse>("/speakers/tags", undefined, body),
  /** Logged in without a write role: the same calls suggest (roadmap 0041.7). */
  suggestSpeaker: (body: SaveSpeakerTagsRequest) =>
    api.put<SpeakerSuggestionAnswer>("/speakers/tags", body),
  suggestSpeakerReset: (body: SpeakerTagRange) =>
    api.delete<SpeakerSuggestionAnswer>("/speakers/tags", undefined, body),
  mySpeakerProposals: (bookId: number, chapter: number, signal?: AbortSignal) =>
    api.get<MySpeakerProposalsResponse>(
      `/speakers/proposals/mine?bibleBookId=${bookId}&chapter=${chapter}`,
      signal,
    ),
  /** Admin/Maintainer: speaker suggestions, pending first. */
  speakerProposals: (page: number, pageSize: number, signal?: AbortSignal) =>
    api.get<SpeakerProposalReviewList>(
      `/maintainer/speakers/proposals?page=${page}&pageSize=${pageSize}`,
      signal,
    ),
  speakerProposalPreview: (id: number, level: number, signal?: AbortSignal) =>
    api.get<SpeakerProposalPreview>(
      `/maintainer/speakers/proposals/${id}/preview?level=${level}`,
      signal,
    ),
  acceptSpeakerProposal: (id: number) =>
    api.post<SpeakerProposal>(`/maintainer/speakers/proposals/${id}/accept`, {}),
  rejectSpeakerProposal: (id: number, reason: string) =>
    api.post<SpeakerProposal>(`/maintainer/speakers/proposals/${id}/reject`, { reason }),
  openSpeakers: (bookId: number | undefined, page: number, signal?: AbortSignal) =>
    api.get<OpenSpeakersResponse>(
      `/maintainer/speakers/open?page=${page}&pageSize=50${bookId ? `&bibleBookId=${bookId}` : ""}`,
      signal,
    ),
  searchSpeakers: (q: string, signal?: AbortSignal) =>
    api.get<SearchSpeakersResponse>(`/speakers?q=${encodeURIComponent(q)}&limit=20`, signal),
  createSpeaker: (nameDe: string, nameEn: string) =>
    api.post<Speaker>("/speakers", { nameDe, nameEn }),
  chapterWords: (bookId: number, chapter: number, level = BASE_LEVEL, signal?: AbortSignal) =>
    api.get<GetWordsOfChapterResponse>(
      `/elberfelder/chapterWords/bookId/${bookId}/chapterId/${chapter}${levelQuery(level)}`,
      signal,
    ),
  verseCrossReferenceTexts: (
    bookId: number,
    chapter: number,
    verse: number,
    level = BASE_LEVEL,
    signal?: AbortSignal,
  ) =>
    api.get<GetVerseCrossReferenceTextsResponse>(
      `/elberfelder/crossReferenceTexts/bookId/${bookId}/chapterId/${chapter}/verseId/${verse}${levelQuery(level)}`,
      signal,
    ),
  /**
   * `includeHidden` (curate mode) is honoured by the server for Admin/Maintainer only: hidden links come with `rating`
   * `hide`. `level` (reader level, omitted for the default) adds `word.mappedWords` on revised verses (roadmap 0024.5).
   */
  chapterCrossReferences: (
    bookId: number,
    chapter: number,
    signal?: AbortSignal,
    includeHidden = false,
    level = BASE_LEVEL,
  ) => {
    const query = new URLSearchParams();
    if (includeHidden) query.set("includeHidden", "true");
    if (level !== BASE_LEVEL) query.set("level", String(level));
    const search = query.size > 0 ? `?${query}` : "";
    return api.get<GetChapterCrossReferencesResponse>(
      `/elberfelder/chapterCrossReferences/bookId/${bookId}/chapterId/${chapter}${search}`,
      signal,
    );
  },
  /** Maintainer: rating and comment of one TSK link (roadmap 0024.3). */
  saveTskCuration: (body: SaveTskCurationRequest) =>
    api.put<TskCurationResponse | TskProposalSubmitted>("/tsk/curation", body),
  /** Maintainer: a new link from a verse to a parsed German reference (roadmap 0024.4). */
  addTskCuration: (body: AddTskCurationRequest) =>
    api.post<TskCurationResponse | TskProposalSubmitted>("/tsk/curation/added", body),
  /** Maintainer: removes an added link (204); the key goes in the body. */
  deleteAddedTskCuration: (body: DeleteAddedTskCurationRequest) =>
    api.delete<TskProposalSubmitted | undefined>("/tsk/curation/added", undefined, body),
  /** Maintainer: links refs of one source verse to a word range of it (roadmap 0024.5). */
  saveTskWordLink: (body: SaveTskWordLinkRequest) =>
    api.put<TskWordLinkResponse | TskProposalsSubmitted>("/tsk/curation/word", body),
  /** Maintainer: removes the word link of refs (key list in the body); answers the states like the PUT. */
  deleteTskWordLink: (body: DeleteTskWordLinkRequest) =>
    api.delete<TskWordLinkResponse | TskProposalsSubmitted>("/tsk/curation/word", undefined, body),
  /** Logged in: the caller's own TSK suggestions, newest first (roadmap 0024.6). */
  myTskProposals: (signal?: AbortSignal) =>
    api.get<MyTskProposalsResponse>("/tsk/proposals/mine", signal),
  /** Admin/Maintainer: pending TSK suggestions in source verse order. */
  tskReviewProposals: (signal?: AbortSignal) =>
    api.get<TskReviewProposalsResponse>("/maintainer/tsk/proposals", signal),
  /** Admin/Maintainer: applies a suggestion; 400 when stale unless `force`. */
  acceptTskProposal: (id: number, force: boolean) =>
    api.post<AcceptTskProposalResponse>(
      `/maintainer/tsk/proposals/${id}/accept`,
      force ? { force: true } : {},
    ),
  /** Admin/Maintainer: rejects a suggestion with an optional reason (max 500). */
  rejectTskProposal: (id: number, reason?: string) =>
    api.post<TskProposal>(`/maintainer/tsk/proposals/${id}/reject`, reason ? { reason } : {}),
  /** Similar verses of every verse of a chapter (roadmap 0027.3), `limit` hits per verse (1–30). */
  similarVerses: (bookId: number, chapter: number, limit: number, signal?: AbortSignal) =>
    api.get<GetSimilarVersesResponse>(
      `/elberfelder/similarVerses/${bookId}/${chapter}?limit=${limit}`,
      signal,
    ),
  /** Up to 30 similar verses of one verse ("mehr anzeigen"). */
  similarVersesOfVerse: (hebRefId: number, signal?: AbortSignal) =>
    api.get<VerseSimilarVerses>(`/elberfelder/similarVerses/verse/${hebRefId}`, signal),
  /** Septuagint text (Swete, Rahlfs labels) of an OT chapter in Elberfelder counting (roadmap 0028.4). */
  lxxChapter: (bookId: number, chapter: number, signal?: AbortSignal) =>
    api.get<GetLxxChapterResponse>(`/lxx/chapter/${bookId}/${chapter}`, signal),
  /** MACULA syntax of a chapter in Elberfelder counting (roadmap 0033.5). */
  syntaxChapter: (bookId: number, chapter: number, signal?: AbortSignal) =>
    api.get<GetSyntaxChapterResponse>(`/syntax/chapter/${bookId}/${chapter}`, signal),
  /** One Septuagint word with tag and lexicon entry (roadmap 0028.5); public, role-dependent (proposed tags for maintainers). */
  lxxWord: (lxxWordId: number, signal?: AbortSignal) =>
    api.get<GetLxxWordResponse>(`/lxx/word/${lxxWordId}`, signal),
  chapterOriginals: (bookId: number, chapter: number, signal?: AbortSignal) =>
    api.get<GetChapterOriginalsResponse>(
      `/elberfelder/chapterOriginals/bookId/${bookId}/chapterId/${chapter}`,
      signal,
    ),
  /** Catalog of the Greek text editions (roadmap 0025), public and cached for a day by the server. */
  greekEditions: (signal?: AbortSignal) =>
    api.get<GetGreekEditionsResponse>("/greekEditions", signal),
  wordDetail: (wordId: number, signal?: AbortSignal) =>
    api.get<GetWordDetailResponse>(`/elberfelder/wordDetail/wordId/${wordId}`, signal),
  verseMapping: (bookId: number, chapter: number, verse: number, signal?: AbortSignal) =>
    api.get<GetVerseMappingResponse>(verseMappingPath(bookId, chapter, verse), signal),
  saveVerseMapping: (
    bookId: number,
    chapter: number,
    verse: number,
    links: VerseMappingLink[],
    clearParts?: boolean,
  ) =>
    api.put<GetVerseMappingResponse>(verseMappingPath(bookId, chapter, verse), {
      links,
      ...(clearParts ? { clearParts: true } : {}),
    }),
  strongsOccurrences: (
    strongs: string,
    page: number,
    pageSize: number,
    filters: StrongsOccurrenceFilters = {},
    signal?: AbortSignal,
  ) => {
    const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (filters.book !== undefined) query.set("book", String(filters.book));
    if (filters.rendering !== undefined) query.set("rendering", filters.rendering);
    if (filters.grammar !== undefined) query.set("grammar", filters.grammar);
    return api.get<GetStrongsOccurrencesResponse>(
      `/elberfelder/strongsOccurrences/strongs/${encodeURIComponent(strongs)}?${query}`,
      signal,
    );
  },
  /** Confirmed Septuagint tags of a Greek Strong's number (roadmap 0028.9); role-dependent (`unconfirmedCount` for maintainers). */
  strongsOccurrencesLxx: (
    strongs: string,
    page: number,
    pageSize: number,
    signal?: AbortSignal,
  ) => {
    const query = new URLSearchParams({
      corpus: "lxx",
      page: String(page),
      pageSize: String(pageSize),
    });
    return api.get<GetStrongsOccurrencesResponse>(
      `/elberfelder/strongsOccurrences/strongs/${encodeURIComponent(strongs)}?${query}`,
      signal,
      { cache: "no-cache" },
    );
  },
  strongsSummary: (strongs: string, signal?: AbortSignal, fresh = false) =>
    api.get<GetStrongsSummaryResponse>(
      `/elberfelder/strongsSummary/strongs/${encodeURIComponent(strongs)}`,
      signal,
      fresh ? { cache: "no-cache" } : undefined,
    ),
  /** Admin/Maintainer only for now (roadmap 0043.6). */
  strongsEquivalents: (strongs: string, signal?: AbortSignal) =>
    api.get<GetStrongsEquivalentsResponse>(
      `/elberfelder/strongsEquivalents/${encodeURIComponent(strongs)}`,
      signal,
    ),
  wordStats: (word: string, testament: WordStatsTestament, pos?: string, signal?: AbortSignal) => {
    const query = new URLSearchParams({ word, testament });
    if (pos) query.set("pos", pos);
    return api.get<GetWordStatsResponse>(`/elberfelder/wordStats?${query}`, signal);
  },
  originalsLookup: (q: string, options: OriginalsLookupOptions = {}, signal?: AbortSignal) => {
    const query = new URLSearchParams({ q });
    if (options.top !== undefined) query.set("top", String(options.top));
    if (options.includeFrequent) query.set("includeFrequent", "true");
    return api.get<OriginalsLookupResponse>(`/elberfelder/search/originals?${query}`, signal);
  },
  sourceWordsLookup: (q: string, limit?: number, signal?: AbortSignal) => {
    const query = new URLSearchParams({ q });
    if (limit !== undefined) query.set("limit", String(limit));
    return api.get<SourceWordsResponse>(`/elberfelder/search/sourcewords?${query}`, signal);
  },
  passageText: (spans: string, level = BASE_LEVEL, signal?: AbortSignal) =>
    api.get<GetPassageTextResponse>(
      `/passageText?${new URLSearchParams({ spans, level: String(level) })}`,
      signal,
    ),
  parseReference: (q: string, signal?: AbortSignal) =>
    api.get<ParseReferenceResponse>(`/references/parse?${new URLSearchParams({ q })}`, signal),
  searchVerses: (q: string, options: SearchVersesOptions = {}, signal?: AbortSignal) => {
    const query = new URLSearchParams({
      q,
      page: String(options.page ?? 1),
      pageSize: String(options.pageSize ?? 20),
    });
    if (options.bookId) query.set("bookId", String(options.bookId));
    if (options.level && options.level !== BASE_LEVEL) query.set("level", String(options.level));
    return api.get<SearchVersesResponse>(`/elberfelder/search/verses?${query}`, signal);
  },
};
