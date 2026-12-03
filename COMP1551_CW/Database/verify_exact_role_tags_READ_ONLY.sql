-- READ-ONLY validation after deploying business-rule update.
-- This script never changes or removes any MySQL data.
USE festival_management;

-- Summary: counts and violations; no changes to stored records.
SELECT COUNT(*) AS total_people,
       COALESCE(SUM(p.role='Performer'),0) AS performers,
       COALESCE(SUM(p.role='Vendor'),0) AS vendors,
       COALESCE(SUM(p.role='Crew'),0) AS crew,
       COALESCE(SUM(p.role='Performer' AND COALESCE(pg.tag_count,0)<>2),0) AS performer_violations,
       COALESCE(SUM(p.role='Vendor' AND COALESCE(vc.tag_count,0)<>3),0) AS vendor_violations,
       COALESCE(SUM(p.role IS NULL OR p.role NOT IN ('Performer','Crew','Vendor')),0) AS people_with_unknown_role
FROM festival_person p
LEFT JOIN (SELECT person_id, COUNT(DISTINCT genre_id) tag_count FROM performer_genre GROUP BY person_id) pg ON pg.person_id=p.person_id
LEFT JOIN (SELECT person_id, COUNT(DISTINCT category_id) tag_count FROM vendor_category GROUP BY person_id) vc ON vc.person_id=p.person_id;

-- Empty result means every performer has exactly 2 distinct genre links.
SELECT p.person_id, p.full_name,
       COUNT(DISTINCT pg.genre_id) AS actual_genre_count
FROM festival_person AS p
LEFT JOIN performer_genre AS pg ON pg.person_id=p.person_id
WHERE p.role='Performer'
GROUP BY p.person_id,p.full_name
HAVING COUNT(DISTINCT pg.genre_id) <> 2;

-- Empty result means every vendor has exactly 3 distinct category links.
SELECT p.person_id, p.full_name,
       COUNT(DISTINCT vc.category_id) AS actual_category_count
FROM festival_person AS p
LEFT JOIN vendor_category AS vc ON vc.person_id=p.person_id
WHERE p.role='Vendor'
GROUP BY p.person_id,p.full_name
HAVING COUNT(DISTINCT vc.category_id) <> 3;
