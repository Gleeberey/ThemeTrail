-- ThemeTrail migration 004: idempotency log of the catalog enrichment service.
-- Apply as a database administrator after 002_importer_role.sql. Idempotent.
--
-- processed_message  ids of the messages that were fully handled. The enrichment service inserts the id in the
--                    same transaction as the import, so a redelivered message is recognised and skipped.
--
-- The importer role may only read and insert rows (no UPDATE, no DELETE); the API role has no access.

BEGIN;

CREATE TABLE IF NOT EXISTS public.processed_message (
    message_id   UUID PRIMARY KEY,
    processed_at TIMESTAMPTZ NOT NULL DEFAULT now()
);

GRANT SELECT, INSERT ON TABLE public.processed_message TO themetrail_importer;

COMMIT;
