-- Optional one-time cleanup for orphaned genre/category dictionary rows.
-- Created for source alignment review, 23 November 2026.
-- Run in MySQL Workbench using an account with DELETE privilege.
-- Back up festival_management before any write migration.
-- This script does NOT drop tables or delete a referenced genre/category.
USE festival_management;

SELECT 'orphan genres before' AS metric, COUNT(*) AS items
FROM genre g LEFT JOIN performer_genre pg ON pg.genre_id = g.genre_id
WHERE pg.genre_id IS NULL;
SELECT 'orphan categories before' AS metric, COUNT(*) AS items
FROM product_category c LEFT JOIN vendor_category vc ON vc.category_id = c.category_id
WHERE vc.category_id IS NULL;

START TRANSACTION;
DELETE g FROM genre AS g
LEFT JOIN performer_genre AS pg ON pg.genre_id = g.genre_id
WHERE pg.genre_id IS NULL;
DELETE c FROM product_category AS c
LEFT JOIN vendor_category AS vc ON vc.category_id = c.category_id
WHERE vc.category_id IS NULL;
COMMIT;

SELECT 'orphan genres after' AS metric, COUNT(*) AS items
FROM genre g LEFT JOIN performer_genre pg ON pg.genre_id = g.genre_id
WHERE pg.genre_id IS NULL;
SELECT 'orphan categories after' AS metric, COUNT(*) AS items
FROM product_category c LEFT JOIN vendor_category vc ON vc.category_id = c.category_id
WHERE vc.category_id IS NULL;
