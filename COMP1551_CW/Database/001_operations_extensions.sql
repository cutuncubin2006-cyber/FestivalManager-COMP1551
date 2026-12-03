
USE festival_management;

CREATE TABLE IF NOT EXISTS festival_task (
    task_id INT NOT NULL AUTO_INCREMENT,
    title VARCHAR(140) NOT NULL,
    stage VARCHAR(60) NOT NULL DEFAULT 'General',
    scheduled_at DATETIME NOT NULL,
    priority ENUM('Low', 'Medium', 'High') NOT NULL DEFAULT 'Medium',
    task_status ENUM('ToDo', 'InProgress', 'Done') NOT NULL DEFAULT 'ToDo',
    owner_person_id INT NULL,
    notes VARCHAR(500) NOT NULL DEFAULT '',
    created_at TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    PRIMARY KEY (task_id),
    KEY ix_task_date_status (scheduled_at, task_status),
    KEY ix_task_priority (priority),
    KEY ix_task_owner (owner_person_id),
    CONSTRAINT fk_festival_task_owner FOREIGN KEY (owner_person_id)
      REFERENCES festival_person(person_id) ON DELETE SET NULL
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS festival_audit_log (
    log_id BIGINT NOT NULL AUTO_INCREMENT,
    entity_type VARCHAR(30) NOT NULL,
    entity_id INT NULL,
    action_name VARCHAR(30) NOT NULL,
    summary VARCHAR(200) NOT NULL,
    happened_at TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (log_id),
    KEY ix_audit_created (happened_at),
    KEY ix_audit_entity (entity_type, entity_id)
) ENGINE=InnoDB;

-- festival_app already has SELECT/INSERT/UPDATE/DELETE on festival_management.*
-- in the original setup. If those privileges were narrowed, grant only these tables.
-- This SELECT confirms both optional tables were created:
SELECT table_name FROM information_schema.tables
WHERE table_schema = DATABASE() AND table_name IN ('festival_task', 'festival_audit_log');
