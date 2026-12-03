-- COMP1551: repeatable demonstration seed (run AFTER databasescheme.sql)
USE festival_management;
START TRANSACTION;

INSERT INTO festival_person (person_id,full_name,telephone,email,role) VALUES
  (1,'Alex Morgan','+447700900001','alex.morgan@example.org','Performer'),
  (2,'Maya Chen','+447700900002','maya.chen@example.org','Performer'),
  (3,'Daniel King','+447700900003','daniel.king@example.org','Crew'),
  (4,'Sofia Patel','+447700900004','sofia.patel@example.org','Crew'),
  (5,'Olivia Reed','+447700900005','olivia.reed@example.org','Vendor'),
  (6,'Noah Brown','+447700900006','noah.brown@example.org','Vendor');

INSERT INTO performer (person_id,fee) VALUES (1,1200.00),(2,1800.00);
INSERT INTO crew (person_id,hourly_rate,employment_type,weekly_hours) VALUES
  (3,18.50,'FullTime',35),
  (4,16.00,'PartTime',20);
INSERT INTO vendor (person_id,vendor_name) VALUES
  (5,'Green Bowl Kitchen'),
  (6,'Festival Threads');

INSERT INTO genre (genre_id,genre_name) VALUES
  (1,'Electronic'),(2,'House'),(3,'Indie'),(4,'Pop');
INSERT INTO performer_genre (person_id,genre_id) VALUES
  (1,1),(1,2),(2,3),(2,4);

INSERT INTO product_category (category_id,category_name) VALUES
  (1,'Vegan Meals'),(2,'Cold Drinks'),(3,'Desserts'),
  (4,'T-Shirts'),(5,'Hats'),(6,'Accessories');
INSERT INTO vendor_category (person_id,category_id) VALUES
  (5,1),(5,2),(5,3),(6,4),(6,5),(6,6);

COMMIT;

-- Verify the sample-data requirement (2 performers, 2 crew, 2 vendors;
-- each performer has 2 genres and each vendor has 3 categories):
SELECT role, COUNT(*) AS number_of_people
FROM festival_person GROUP BY role ORDER BY role;
SELECT p.person_id, p.full_name, COUNT(pg.genre_id) AS genre_count
FROM festival_person p JOIN performer_genre pg ON p.person_id=pg.person_id
GROUP BY p.person_id,p.full_name ORDER BY p.person_id;
SELECT p.person_id, p.full_name, COUNT(vc.category_id) AS category_count
FROM festival_person p JOIN vendor_category vc ON p.person_id=vc.person_id
GROUP BY p.person_id,p.full_name ORDER BY p.person_id;
