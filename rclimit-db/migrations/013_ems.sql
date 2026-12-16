-- 013: EMS module. Employee master, per-tenant numeric employee-code sequence,
-- user-to-employee mapping, and employee time tracking entries.
-- See docs/ems_foundation_specification.md.

CREATE SCHEMA IF NOT EXISTS ems;

-- Next numeric employee code per tenant ('1', '2', '3', ...).
CREATE TABLE ems.employee_code_sequences (
    tenant_id  UUID   PRIMARY KEY,
    next_value BIGINT NOT NULL DEFAULT 1 CONSTRAINT ck_employee_code_sequences_positive CHECK (next_value >= 1)
);

CREATE TABLE ems.employees (
    employee_id     UUID         PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id       UUID         NOT NULL,
    employee_code   VARCHAR(30)  NOT NULL,
    full_name       VARCHAR(200) NOT NULL,
    email           VARCHAR(320),
    phone_number    VARCHAR(20),
    designation     VARCHAR(100),
    department      VARCHAR(100),
    date_of_joining DATE,
    is_active       BOOLEAN      NOT NULL DEFAULT TRUE,
    created_at      TIMESTAMPTZ  NOT NULL DEFAULT now(),
    created_by      UUID,
    updated_at      TIMESTAMPTZ,
    CONSTRAINT uq_employees_tenant_code UNIQUE (tenant_id, employee_code),
    CONSTRAINT uq_employees_tenant_id   UNIQUE (tenant_id, employee_id)
);

CREATE INDEX ix_employees_tenant_name ON ems.employees (tenant_id, full_name);

-- Many users may map to one employee; a user maps to at most one employee.
-- user_id is a plain reference to auth.users.user_id (no cross-schema FK).
CREATE TABLE ems.user_employee_map (
    map_id      UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id   UUID        NOT NULL,
    user_id     UUID        NOT NULL,
    employee_id UUID        NOT NULL,
    created_at  TIMESTAMPTZ NOT NULL DEFAULT now(),
    created_by  UUID,
    CONSTRAINT uq_user_employee_map_user     UNIQUE (user_id),
    CONSTRAINT fk_user_employee_map_employee FOREIGN KEY (tenant_id, employee_id)
        REFERENCES ems.employees (tenant_id, employee_id)
);

CREATE INDEX ix_user_employee_map_employee    ON ems.user_employee_map (employee_id);
CREATE INDEX ix_user_employee_map_tenant_user ON ems.user_employee_map (tenant_id, user_id);

-- Time entries are tracked per employee. Multiple sessions per day are allowed,
-- with at most one open entry per employee enforced by uq_time_entries_open.
-- local_date and auto_close_at are stamped at clock-in from the tenant's timezone,
-- keeping the auto-close worker self-contained inside the ems schema.
CREATE TABLE ems.time_entries (
    time_entry_id       UUID        PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id           UUID        NOT NULL,
    employee_id         UUID        NOT NULL,
    recorded_by_user_id UUID        NOT NULL,
    closed_by_user_id   UUID,
    local_date          DATE        NOT NULL,
    auto_close_at       TIMESTAMPTZ NOT NULL,
    time_in_at          TIMESTAMPTZ NOT NULL,
    time_out_at         TIMESTAMPTZ,
    time_in_ip          VARCHAR(64),
    time_out_ip         VARCHAR(64),
    close_reason        VARCHAR(20),
    notes               VARCHAR(500),
    created_at          TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT fk_time_entries_employee          FOREIGN KEY (tenant_id, employee_id)
        REFERENCES ems.employees (tenant_id, employee_id),
    CONSTRAINT ck_time_entries_auto_close_after_in CHECK (auto_close_at > time_in_at),
    CONSTRAINT ck_time_entries_out_after_in        CHECK (time_out_at IS NULL OR time_out_at > time_in_at),
    CONSTRAINT ck_time_entries_close_reason        CHECK (
        (close_reason IS NULL OR close_reason IN ('MANUAL', 'AUTO_DAY_END'))
        AND ((time_out_at IS NULL) = (close_reason IS NULL))
    ),
    CONSTRAINT ck_time_entries_closed_by           CHECK (
        close_reason IS DISTINCT FROM 'AUTO_DAY_END' OR closed_by_user_id IS NULL
    )
);

CREATE UNIQUE INDEX uq_time_entries_open       ON ems.time_entries (employee_id) WHERE time_out_at IS NULL;
CREATE INDEX ix_time_entries_open_auto_close   ON ems.time_entries (auto_close_at) WHERE time_out_at IS NULL;
CREATE INDEX ix_time_entries_employee_date     ON ems.time_entries (tenant_id, employee_id, local_date DESC, time_in_at DESC);
CREATE INDEX ix_time_entries_tenant_date       ON ems.time_entries (tenant_id, local_date DESC, time_in_at DESC);

-- Grants for app_user (matches 010_app_role_grants.sql without modifying an applied migration).
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'app_user') THEN
        GRANT USAGE ON SCHEMA ems TO app_user;
        GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA ems TO app_user;
        GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA ems TO app_user;
        ALTER DEFAULT PRIVILEGES IN SCHEMA ems
            GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app_user;
        ALTER DEFAULT PRIVILEGES IN SCHEMA ems
            GRANT USAGE, SELECT ON SEQUENCES TO app_user;
    END IF;
END
$$;
