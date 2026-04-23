-- ============================================================================
-- Compare table (mirrors the wishlist table schema)
-- ----------------------------------------------------------------------------
-- Anonymous users are tracked by ip_address, authenticated users by email.
-- When a visitor signs in, the CompareDataBaseLayer migrates ip_address rows
-- to the user's email, identical to the wishlist flow.
-- ============================================================================

CREATE TABLE IF NOT EXISTS compare (
    id            UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    email         TEXT        NULL,
    ip_address    TEXT        NULL,
    product_id    UUID        NOT NULL REFERENCES products(id) ON DELETE CASCADE,
    created_at    TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- A product can only appear once per identity. We guarantee this with partial
-- unique indexes because either email OR ip_address is NULL at any given time.
CREATE UNIQUE INDEX IF NOT EXISTS ux_compare_email_product
    ON compare (email, product_id)
    WHERE email IS NOT NULL;

CREATE UNIQUE INDEX IF NOT EXISTS ux_compare_ip_product
    ON compare (ip_address, product_id)
    WHERE ip_address IS NOT NULL AND email IS NULL;

-- Supports quick reads in GetCompareProducts (filter by identity, order by age).
CREATE INDEX IF NOT EXISTS ix_compare_email_created
    ON compare (email, created_at)
    WHERE email IS NOT NULL;

CREATE INDEX IF NOT EXISTS ix_compare_ip_created
    ON compare (ip_address, created_at)
    WHERE ip_address IS NOT NULL;

-- If gen_random_uuid() is not present in the target DB install pgcrypto first:
-- CREATE EXTENSION IF NOT EXISTS pgcrypto;
