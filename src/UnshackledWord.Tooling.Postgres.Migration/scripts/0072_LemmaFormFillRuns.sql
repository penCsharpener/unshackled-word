-- Roadmap 0037.11: agent mode form-fill (AI proposals for empty slots of the Grammatik tables). Idempotent.

CREATE TABLE IF NOT EXISTS "unshackled-word"."LemmaFormFillRuns"
(
    "AgentRunId"  int4         NOT NULL,
    "TableFilter" varchar(80)  NULL,
    CONSTRAINT "LemmaFormFillRuns_PK" PRIMARY KEY ("AgentRunId"),
    CONSTRAINT "LemmaFormFillRuns_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE CASCADE
);

COMMENT ON TABLE "unshackled-word"."LemmaFormFillRuns" IS 'Settings of a form-fill run (roadmap 0037.11) that do not fit the AgentRuns columns: the table filter.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormFillRuns"."TableFilter" IS 'Table id or prefix of the paradigm tables to fill (finite.indicative.*, participle.*); NULL = every table. Language and part of speech are in AgentRuns.BibleBookId (FormGlossSelection).';

CREATE TABLE IF NOT EXISTS "unshackled-word"."LemmaFormFillRunItems"
(
    "Id"          int4         GENERATED ALWAYS AS IDENTITY,
    "AgentRunId"  int4         NOT NULL,
    "LemmaKey"    varchar(120) NOT NULL,
    "Code"        varchar(30)  NOT NULL,
    "Kind"        varchar(10)  NOT NULL,
    "Form"        text         NULL,
    "Reason"      text         NULL,
    "CreatedAt"   timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT "LemmaFormFillRunItems_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "LemmaFormFillRunItems_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE CASCADE,
    CONSTRAINT "LemmaFormFillRunItems_UQ" UNIQUE ("AgentRunId", "LemmaKey", "Code"),
    CONSTRAINT "LemmaFormFillRunItems_Kind_CK" CHECK ("Kind" IN ('null', 'rejected', 'extra'))
);

COMMENT ON TABLE "unshackled-word"."LemmaFormFillRunItems" IS 'Run report of mode form-fill (roadmap 0037.11): slots the model answered null ("this word has no such form"), answers the validator rejected after the retry, and codes answered that were not asked. Accepted answers are the proposed LemmaFormAdditions rows with this AgentRunId; nothing here is public.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormFillRunItems"."Kind" IS 'null = the model said the form does not exist (stored nowhere else); rejected = the validator refused the answer (Form, Reason); extra = code not asked.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormFillRunItems"."Form" IS 'The rejected form as answered; NULL for null and extra items.';
