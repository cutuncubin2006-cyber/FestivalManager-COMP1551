-- COMP1551: Music Festival Management System schema (MySQL 8.0.16+)
-- WARNING: destructive rebuild. Run only against a database you may replace.
-- Application rule (FestivalService): each Performer must have exactly 2
-- distinct genres and each Vendor exactly 3 distinct product categories.
-- MySQL enforces FK and unique links, NOT the per-person link counts;
-- direct SQL writes must honour the service rule. Do not execute the DROP on live data.

DROP DATABASE IF EXISTS festival_management;
CREATE DATABASE festival_management
  CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
USE festival_management;

-- Base table: contact and role data for ALL three subtypes.
CREATE TABLE festival_person (
    person_id INT NOT NULL AUTO_INCREMENT,
    full_name VARCHAR(120) NOT NULL,
    telephone VARCHAR(25) NOT NULL,
    email VARCHAR(254) NOT NULL,
    role ENUM('Performer','Crew','Vendor') NOT NULL,
    PRIMARY KEY (person_id),
    CONSTRAINT uq_festival_person_email UNIQUE (email),
    CONSTRAINT chk_festival_person_name CHECK (CHAR_LENGTH(TRIM(full_name)) > 0),
    CONSTRAINT chk_festival_person_phone CHECK (CHAR_LENGTH(TRIM(telephone)) > 0)
) ENGINE=InnoDB;

-- One-to-one derived entities share their PK with the parent table.
CREATE TABLE performer (
    person_id INT NOT NULL,
    fee DECIMAL(10,2) NOT NULL,
    PRIMARY KEY (person_id),
    CONSTRAINT fk_performer_person FOREIGN KEY (person_id)
      REFERENCES festival_person(person_id) ON DELETE CASCADE,
    CONSTRAINT chk_performer_fee CHECK (fee >= 0)
) ENGINE=InnoDB;

CREATE TABLE crew (
    person_id INT NOT NULL,
    hourly_rate DECIMAL(10,2) NOT NULL,
    employment_type ENUM('FullTime','PartTime') NOT NULL,
    weekly_hours TINYINT UNSIGNED NOT NULL,
    PRIMARY KEY (person_id),
    CONSTRAINT fk_crew_person FOREIGN KEY (person_id)
      REFERENCES festival_person(person_id) ON DELETE CASCADE,
    CONSTRAINT chk_crew_rate CHECK (hourly_rate >= 0),
    CONSTRAINT chk_crew_hours CHECK (
      (employment_type = 'FullTime' AND weekly_hours BETWEEN 25 AND 40) OR
      (employment_type = 'PartTime' AND weekly_hours BETWEEN 1 AND 24)
    )
) ENGINE=InnoDB;

CREATE TABLE vendor (
    person_id INT NOT NULL,
    vendor_name VARCHAR(120) NOT NULL,
    PRIMARY KEY (person_id),
    CONSTRAINT fk_vendor_person FOREIGN KEY (person_id)
      REFERENCES festival_person(person_id) ON DELETE CASCADE,
    CONSTRAINT chk_vendor_name CHECK (CHAR_LENGTH(TRIM(vendor_name)) > 0)
) ENGINE=InnoDB;

-- Normalized genre/category dictionaries: reusable across people.
CREATE TABLE genre (
    genre_id INT NOT NULL AUTO_INCREMENT,
    genre_name VARCHAR(60) NOT NULL,
    PRIMARY KEY (genre_id),
    CONSTRAINT uq_genre_name UNIQUE (genre_name),
    CONSTRAINT chk_genre_name CHECK (CHAR_LENGTH(TRIM(genre_name)) > 0)
) ENGINE=InnoDB;

CREATE TABLE product_category (
    category_id INT NOT NULL AUTO_INCREMENT,
    category_name VARCHAR(80) NOT NULL,
    PRIMARY KEY (category_id),
    CONSTRAINT uq_category_name UNIQUE (category_name),
    CONSTRAINT chk_category_name CHECK (CHAR_LENGTH(TRIM(category_name)) > 0)
) ENGINE=InnoDB;

-- Many-to-many junctions: a person can be associated with multiple tags.
CREATE TABLE performer_genre (
    person_id INT NOT NULL,
    genre_id INT NOT NULL,
    PRIMARY KEY (person_id, genre_id),
    CONSTRAINT fk_pg_performer FOREIGN KEY (person_id)
      REFERENCES performer(person_id) ON DELETE CASCADE,
    CONSTRAINT fk_pg_genre FOREIGN KEY (genre_id)
      REFERENCES genre(genre_id) ON DELETE RESTRICT
) ENGINE=InnoDB;

CREATE TABLE vendor_category (
    person_id INT NOT NULL,
    category_id INT NOT NULL,
    PRIMARY KEY (person_id, category_id),
    CONSTRAINT fk_vc_vendor FOREIGN KEY (person_id)
      REFERENCES vendor(person_id) ON DELETE CASCADE,
    CONSTRAINT fk_vc_category FOREIGN KEY (category_id)
      REFERENCES product_category(category_id) ON DELETE RESTRICT
) ENGINE=InnoDB;
