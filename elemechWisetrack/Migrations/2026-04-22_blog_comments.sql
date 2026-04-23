-- ============================================================================
-- Blog comments table
-- ----------------------------------------------------------------------------
-- Anonymous visitors can leave a comment with name + email + body. Signed-in
-- users are resolved server-side via the bearer token (email claim) so we also
-- keep an optional user_id. We support single-level replies through parent_id.
-- ============================================================================

-- pgcrypto gives us gen_random_uuid(); guarded so re-runs are safe.
CREATE EXTENSION IF NOT EXISTS pgcrypto;

CREATE TABLE IF NOT EXISTS blog_comments (
    id          UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    blog_id     UUID        NOT NULL REFERENCES blogs(id) ON DELETE CASCADE,
    parent_id   UUID        NULL REFERENCES blog_comments(id) ON DELETE CASCADE,
    user_id     UUID        NULL,
    name        TEXT        NOT NULL,
    email       TEXT        NULL,
    rating      SMALLINT    NULL CHECK (rating IS NULL OR (rating BETWEEN 0 AND 5)),
    body        TEXT        NOT NULL,
    is_approved BOOLEAN     NOT NULL DEFAULT TRUE,
    ip_address  TEXT        NULL,
    created_at  TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Read pattern: list all comments for a blog, newest first, ideally already
-- sorted parent → reply. We use created_at ordering on the client; the index
-- supports the common filter predicate.
CREATE INDEX IF NOT EXISTS ix_blog_comments_blog_created
    ON blog_comments (blog_id, created_at DESC)
    WHERE is_approved = TRUE;

CREATE INDEX IF NOT EXISTS ix_blog_comments_parent
    ON blog_comments (parent_id)
    WHERE parent_id IS NOT NULL;
