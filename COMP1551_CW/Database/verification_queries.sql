-- COMP1551 read-only smoke-test queries, safe for seeded data.
-- Run in MySQL Workbench AFTER databasescheme.sql and sampledata.sql.
USE festival_management;

-- Expected: Performer=2, Crew=2, Vendor=2 for the original seed.
SELECT role, COUNT(*) AS record_count
FROM festival_person GROUP BY role ORDER BY role;

-- Expected: two rows, each with genre_count = 2.
SELECT p.person_id, p.full_name, COUNT(pg.genre_id) AS genre_count
FROM festival_person p JOIN performer_genre pg ON p.person_id=pg.person_id
GROUP BY p.person_id,p.full_name ORDER BY p.person_id;

-- Expected: two rows, each with category_count = 3.
SELECT p.person_id, p.full_name, COUNT(vc.category_id) AS category_count
FROM festival_person p JOIN vendor_category vc ON p.person_id=vc.person_id
GROUP BY p.person_id,p.full_name ORDER BY p.person_id;

-- Expected on original seed: performer_fees=3000.00, weekly_crew=967.50.
SELECT (SELECT SUM(fee) FROM performer) AS performer_fees,
       (SELECT SUM(hourly_rate * weekly_hours) FROM crew) AS weekly_crew;

-- Expected: empty result (no duplicate emails with case-insensitive collation).
SELECT email, COUNT(*) AS duplicate_count FROM festival_person
GROUP BY email HAVING COUNT(*) > 1;

-- After manually deleting a person, verify dependent links are gone.
SELECT pg.person_id FROM performer_genre pg
LEFT JOIN performer pe ON pe.person_id=pg.person_id
WHERE pe.person_id IS NULL;
SELECT vc.person_id FROM vendor_category vc
LEFT JOIN vendor v ON v.person_id=vc.person_id
WHERE v.person_id IS NULL;
