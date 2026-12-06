import type {
  CompositionEntry,
  CompositionProposalsPage,
  CompositionSet,
} from "@/lib/composition/reviewApi";

// Word composition review fixtures (roadmap 0034.13f), shaped like `CompositionReviewContracts.cs` answers.

export const proposedEpignosis: CompositionSet = {
  status: "proposed",
  outcome: "links",
  source: "ai",
  note: "ἐπί + γνῶσις, compound noun",
  confidence: "high",
  agentRunId: 12,
  updatedAt: "2026-12-06T10:00:00Z",
  parts: [
    {
      position: 1,
      kind: "prefix",
      key: "G1909",
      hedged: false,
      lemma: "ἐπί",
      transliteration: "epi",
      gloss: "on",
    },
    {
      position: 2,
      kind: "stem",
      key: "G1108",
      hedged: false,
      lemma: "γνῶσις",
      transliteration: "gnōsis",
      gloss: "knowledge",
    },
  ],
};

/** G1922 with an open AI proposal and nothing confirmed. */
export const entryWithProposal: CompositionEntry = {
  key: "G1922",
  lemma: "ἐπίγνωσις",
  transliteration: "epignōsis",
  gloss: "knowledge",
  language: "greek",
  state: "unchecked",
  proposed: proposedEpignosis,
};

/** G3144 confirmed as primitive by hand, no proposal. */
export const entryConfirmed: CompositionEntry = {
  key: "G3144",
  lemma: "μάρτυς",
  transliteration: "martus",
  gloss: "witness",
  language: "greek",
  state: "primitive",
  confirmed: {
    status: "confirmed",
    outcome: "primitive",
    source: "human",
    updatedAt: "2026-12-05T10:00:00Z",
    parts: [],
  },
};

const reviewEntry = (key: string, lemma: string, partKey: string): CompositionEntry => ({
  key,
  lemma,
  gloss: `gloss ${key}`,
  language: "greek",
  state: "unchecked",
  proposed: {
    ...proposedEpignosis,
    parts: [
      {
        position: 1,
        kind: "derivedFrom",
        key: partKey,
        hedged: false,
        lemma: `lemma ${partKey}`,
      },
    ],
  },
});

/** One page of the review list: three proposals, the second one beside a confirmed text-parse set. */
export const proposalsPage: CompositionProposalsPage = {
  total: 3,
  page: 1,
  pageSize: 50,
  entries: [
    reviewEntry("G4100", "πιστεύω", "G4102"),
    {
      ...reviewEntry("G4102", "πίστις", "G3982"),
      state: "unknown",
      confirmed: {
        status: "confirmed",
        outcome: "unknown",
        source: "text-parse",
        updatedAt: "2026-12-01T10:00:00Z",
        parts: [],
      },
    },
    reviewEntry("G2564", "καλέω", "G2821"),
  ],
};
