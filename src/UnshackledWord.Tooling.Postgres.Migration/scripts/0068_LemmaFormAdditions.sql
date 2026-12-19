-- Added forms of the Grammatik page (roadmap 0037.6b, docs/roadmaps/0037-grammar-forms/03-data-model.md "Added forms").
--   LemmaFormAdditions  forms a maintainer adds because textbooks list them (λύομεν for λύω); content, part of the repo seed
--                       (assets/seed/grammar/form-additions.csv). Keyed by LemmaKey without FK to the derived LemmaFormGroups, so every
--                       rebuild keeps them; the rebuild and GrammarFormAdditionService copy them into LemmaForms as Corpus = 'added'.
-- Schema fix of 0067: "LemmaForms_UQ" now includes "Suffix" (NULLS NOT DISTINCT, Greek rows have none), so Hebrew forms that differ only
-- by their pronominal suffix are two rows instead of being skipped.
-- Changes of added forms write the admin log: extend "AdminLog_Action_CK" (migrations 0035, 0043, 0046, 0060, 0066) by
-- lemma_form_added, lemma_form_updated, lemma_form_removed.
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."LemmaFormAdditions"
(
    "Id"         int4         GENERATED ALWAYS AS IDENTITY,
    "LemmaKey"   varchar(120) NOT NULL,
    "Strongs"    varchar(20)  NOT NULL,
    "Code"       varchar(30)  NOT NULL,
    "Suffix"     varchar(4)   NOT NULL DEFAULT '',
    "Form"       varchar(100) NOT NULL,
    "FormKey"    varchar(100) NOT NULL,
    "Source"     varchar(300) NOT NULL DEFAULT '',
    "UserId"     int4         NULL,
    "CreatedAt"  timestamptz  NOT NULL DEFAULT now(),
    "UpdatedAt"  timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT "LemmaFormAdditions_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "LemmaFormAdditions_UQ" UNIQUE ("LemmaKey", "Code", "Suffix", "FormKey"),
    CONSTRAINT "LemmaFormAdditions_Users_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "LemmaFormAdditions_Form_CK" CHECK (char_length(btrim("Form")) > 0 AND char_length(btrim("FormKey")) > 0)
);

COMMENT ON TABLE "unshackled-word"."LemmaFormAdditions" IS 'Forms a maintainer added to a lemma of the Grammatik page (roadmap 0037.6b); content, seeded (grammar/form-additions.csv), copied into LemmaForms as Corpus = added by every rebuild.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormAdditions"."LemmaKey" IS 'LemmaFormGroups.LemmaKey (''G3089 λύω''); no FK: the groups are derived and rebuilt.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormAdditions"."Strongs" IS 'The Strong''s variant of the group the form belongs to (H6965I); for single-variant groups the variant itself.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormAdditions"."Code" IS 'Robinson code (V-PAI-1P) or the root segment of the Hebrew grammar code (Vqp1cp), validated against the group''s part of speech.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormAdditions"."Suffix" IS 'Hebrew pronominal suffix PGN (3ms); empty for Greek and forms without suffix.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormAdditions"."FormKey" IS 'FormKeyNormalizer key, as in LemmaForms.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormAdditions"."Source" IS 'Why the form was added, e.g. ''Standardparadigma der Grammatiken''.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormAdditions"."UserId" IS 'Who added or last changed it; NULL after a seed import.';

-- 0067 left the suffix out of the key; recreate it with the suffix (also when 0067 already created the old one)
ALTER TABLE "unshackled-word"."LemmaForms" DROP CONSTRAINT IF EXISTS "LemmaForms_UQ";

ALTER TABLE "unshackled-word"."LemmaForms"
    ADD CONSTRAINT "LemmaForms_UQ" UNIQUE NULLS NOT DISTINCT ("GroupId", "Strongs", "Corpus", "Status", "Code", "Suffix", "FormKey");

ALTER TABLE "unshackled-word"."AdminLog" DROP CONSTRAINT IF EXISTS "AdminLog_Action_CK";

ALTER TABLE "unshackled-word"."AdminLog"
    ADD CONSTRAINT "AdminLog_Action_CK" CHECK ("Action" IN (
        'user_created', 'user_updated', 'role_granted', 'role_revoked', 'user_deactivated', 'user_reactivated',
        'password_reset_sent', 'welcome_sent', 'invite_created', 'invite_revoked', 'invite_emailed',
        'note_approved', 'note_rejected', 'note_hidden', 'note_unhidden',
        'tsk_proposal_accepted', 'tsk_proposal_rejected',
        'ai_key_set', 'ai_key_removed', 'ai_keys_rewrapped',
        'app_setting_changed',
        'lemma_form_added', 'lemma_form_updated', 'lemma_form_removed'
    ));
