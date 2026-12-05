-- The standards knowledge base schema (architecture, section 6: the standards chunk).
-- Runs against the "standards" database on gatehousepg as an Entra administrator:
--   psql "host=gatehousepg.postgres.database.azure.com dbname=standards user=<entra upn> sslmode=require" -f db/standards-schema.sql
-- (the access token is the password; az account get-access-token --resource-type oss-rdbms)
-- Idempotent: safe to run again.

CREATE EXTENSION IF NOT EXISTS vector;

-- One row per source document, named EXACTLY as the register's frameworks tokens
-- (register/README.md): the retrieval filter is equality on these names.
CREATE TABLE IF NOT EXISTS documents (
    name          text PRIMARY KEY,
    title_en      text NOT NULL,
    title_fr      text,
    source_url    text NOT NULL,
    language      text NOT NULL DEFAULT 'en',
    fetched_at    timestamptz,
    content_hash  text
);

-- One row per requirement chunk. Only 'published' chunks enter a snapshot; a draft is
-- invisible, and a chunk a publish no longer produces is retired, never deleted or rewritten.
CREATE TABLE IF NOT EXISTS chunks (
    id            text PRIMARY KEY,          -- stable: document name + section slug + version
    document      text NOT NULL REFERENCES documents(name),
    title         text NOT NULL,             -- the section heading, human readable
    version       integer NOT NULL DEFAULT 1,
    status        text NOT NULL DEFAULT 'draft'
                  CHECK (status IN ('draft', 'published', 'retired')),
    scope         text,                      -- e.g. 'automated decisions', free text facet
    type          text NOT NULL DEFAULT 'standard'
                  CHECK (type IN ('standard', 'guideline', 'principle')),
    body          text NOT NULL,             -- the requirement text the finding cites
    embedding     vector(1536),              -- text-embedding-3-small; dimension is a decision
    source_url    text NOT NULL,             -- deep link with the anchor, shown in findings
    effective_date date,
    created_at    timestamptz NOT NULL DEFAULT now(),
    role          text,                      -- judge, gate, attach or context, from the reviewed role file (standards/roles)
    attach_to     text[] NOT NULL DEFAULT '{}', -- for attach: the judged chunks it is read with, by name
    kind          text NOT NULL DEFAULT 'section', -- section, item, definition, clause or row, from the page structure
    clause        text                       -- the instrument's own number when the chunk is one clause
);

-- Added on 10 November 2026, for a database made before these columns existed. The indexer
-- holds the same four lines (src/Gatehouse.Standards/StandardsSchema.cs) and runs one at the
-- start of a run only for a column that is missing (NpgsqlStandardsStore.EnsureSchemaAsync).
-- On a database that has all four it changes no table, so its identity needs no right to.
ALTER TABLE chunks ADD COLUMN IF NOT EXISTS role text;
ALTER TABLE chunks ADD COLUMN IF NOT EXISTS attach_to text[] NOT NULL DEFAULT '{}';
ALTER TABLE chunks ADD COLUMN IF NOT EXISTS kind text NOT NULL DEFAULT 'section';
ALTER TABLE chunks ADD COLUMN IF NOT EXISTS clause text;

-- A snapshot is the set of published chunks at a moment. The id travels into every
-- run record and into Last assessed snapshot on the work item; a newer snapshot is
-- what raises ReassessmentRequired (outcome 1).
CREATE TABLE IF NOT EXISTS snapshots (
    id            text PRIMARY KEY,          -- hash over the ordered (chunk id, version) pairs
    published_at  timestamptz NOT NULL DEFAULT now(),
    note          text
);

CREATE TABLE IF NOT EXISTS snapshot_chunks (
    snapshot_id   text NOT NULL REFERENCES snapshots(id),
    chunk_id      text NOT NULL REFERENCES chunks(id),
    PRIMARY KEY (snapshot_id, chunk_id)
);

-- Retrieval is always: chunks in the named snapshot, document in the system's
-- frameworks list. A snapshot holds what was published when it was saved, and a chunk
-- retired later stays in it, so an old run can be reproduced. The filter is built by the
-- application, never from model output or user input (architecture, section 6).
CREATE INDEX IF NOT EXISTS chunks_document_status ON chunks (document, status);
CREATE INDEX IF NOT EXISTS chunks_embedding ON chunks
    USING hnsw (embedding vector_cosine_ops);
