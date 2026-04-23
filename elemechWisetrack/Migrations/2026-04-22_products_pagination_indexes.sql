-- =============================================================================
-- Indexes required for fast cursor-based pagination of /api/products/list
-- =============================================================================
-- Run this ONCE against the production Postgres database.
--
-- Why these indexes matter:
--   The paginated list orders by (createddate DESC, id DESC) and keyset-paginates
--   with the tuple comparison  (createddate, id) < (@cursor_date, @cursor_id).
--   Without a matching index, every page requires a full sort of the products
--   table — fatal at 300k+ rows. With the composite index below Postgres does
--   an index-only range scan: constant time regardless of page depth.
--
-- The remaining indexes back the WHERE-clause filters (brand/category/color/size)
-- and the ILIKE search so the planner never falls back to a sequential scan.
-- =============================================================================

-- CONCURRENTLY lets the index build without blocking writes. Safe to run live.
-- DROP if you re-run after tweaking definitions.

-- 1) Keyset-pagination index (MOST IMPORTANT). Partial on isdeleted = false
--    because every list query adds that predicate — a partial index is smaller
--    and avoids scanning soft-deleted rows entirely.
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_products_keyset_active
    ON products (createddate DESC, id DESC)
    WHERE isdeleted = false;

-- 2) Filter lookup indexes. Each one covers (filter_column, createddate DESC, id DESC)
--    so Postgres can use the same index for the WHERE + ORDER BY on filtered pages.
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_products_brandid_keyset
    ON products (brandid, createddate DESC, id DESC)
    WHERE isdeleted = false;

CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_products_categoryid_keyset
    ON products (categoryid, createddate DESC, id DESC)
    WHERE isdeleted = false;

CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_products_subcategoryid_keyset
    ON products (subcategoryid, createddate DESC, id DESC)
    WHERE isdeleted = false AND subcategoryid IS NOT NULL;

CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_products_colorid_keyset
    ON products (colorid, createddate DESC, id DESC)
    WHERE isdeleted = false AND colorid IS NOT NULL;

CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_products_sizeid_keyset
    ON products (sizeid, createddate DESC, id DESC)
    WHERE isdeleted = false AND sizeid IS NOT NULL;

-- 3) Trigram indexes for ILIKE '%term%' search. Requires the pg_trgm extension.
--    Without these, every ILIKE on 300k rows is a sequential scan.
CREATE EXTENSION IF NOT EXISTS pg_trgm;

CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_products_name_trgm
    ON products USING gin (name gin_trgm_ops);

CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_products_sku_trgm
    ON products USING gin (sku gin_trgm_ops)
    WHERE sku IS NOT NULL;

-- Optional: if product descriptions are frequently searched, uncomment.
-- CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_products_shortdesc_trgm
--     ON products USING gin (shortdescription gin_trgm_ops);

-- 4) Supporting index for the recursive category descendants CTE.
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_categories_parentid
    ON categories (parentid)
    WHERE parentid IS NOT NULL;

-- =============================================================================
-- After running, verify the planner is picking these up:
--   EXPLAIN (ANALYZE, BUFFERS)
--   SELECT p.id FROM products p
--   WHERE p.isdeleted = false
--   ORDER BY p.createddate DESC, p.id DESC
--   LIMIT 51;
-- Should show  "Index Scan ... using ix_products_keyset_active"  and a
-- planning + execution time of a few milliseconds no matter how big the table.
-- =============================================================================
