-- Maintainers hide and show colour layers (roadmap 0044.11, docs/roadmaps/0044-color-coding/05-api-and-seed.md): extends "AdminLog_Action_CK" (0084)
-- by color_layer_hidden and color_layer_unhidden.
--
-- Idempotent: safe to run again.

ALTER TABLE "unshackled-word"."AdminLog" DROP CONSTRAINT IF EXISTS "AdminLog_Action_CK";

ALTER TABLE "unshackled-word"."AdminLog"
    ADD CONSTRAINT "AdminLog_Action_CK" CHECK ("Action" IN (
        'user_created', 'user_updated', 'role_granted', 'role_revoked', 'user_deactivated', 'user_reactivated',
        'password_reset_sent', 'welcome_sent', 'invite_created', 'invite_revoked', 'invite_emailed',
        'note_approved', 'note_rejected', 'note_hidden', 'note_unhidden',
        'tsk_proposal_accepted', 'tsk_proposal_rejected',
        'ai_key_set', 'ai_key_removed', 'ai_keys_rewrapped',
        'app_setting_changed',
        'lemma_form_added', 'lemma_form_updated', 'lemma_form_removed',
        'print_layout_created', 'print_layout_updated', 'print_layout_deleted',
        'print_layout_accepted', 'print_layout_rejected', 'print_layout_proposal_accepted', 'print_layout_proposal_rejected',
        'speaker_proposal_accepted', 'speaker_proposal_rejected',
        'color_layer_hidden', 'color_layer_unhidden'
    ));
