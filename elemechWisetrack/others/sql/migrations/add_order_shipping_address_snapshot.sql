-- Preserve delivery address on orders when user deletes saved addresses.
-- Run once against your PostgreSQL database.

ALTER TABLE orders
    ADD COLUMN IF NOT EXISTS shipping_full_name VARCHAR(100) NULL,
    ADD COLUMN IF NOT EXISTS shipping_phone_number VARCHAR(15) NULL,
    ADD COLUMN IF NOT EXISTS shipping_address_line1 TEXT NULL,
    ADD COLUMN IF NOT EXISTS shipping_address_line2 TEXT NULL,
    ADD COLUMN IF NOT EXISTS shipping_city VARCHAR(50) NULL,
    ADD COLUMN IF NOT EXISTS shipping_state VARCHAR(50) NULL,
    ADD COLUMN IF NOT EXISTS shipping_country VARCHAR(50) NULL,
    ADD COLUMN IF NOT EXISTS shipping_postal_code VARCHAR(10) NULL,
    ADD COLUMN IF NOT EXISTS shipping_address_type VARCHAR(20) NULL;

-- Backfill existing orders from address_details where still linked.
UPDATE orders o
SET
    shipping_full_name = a.full_name,
    shipping_phone_number = a.phone_number,
    shipping_address_line1 = a.address_line1,
    shipping_address_line2 = a.address_line2,
    shipping_city = a.city,
    shipping_state = a.state,
    shipping_country = a.country,
    shipping_postal_code = a.postal_code,
    shipping_address_type = a.address_type
FROM address_details a
WHERE o.address_id = a.id
  AND o.shipping_full_name IS NULL;
