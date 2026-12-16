-- 012: System module. Per-tenant IANA timezone on tenant_settings (docs/ems_foundation_specification.md §3.1).
-- Kept separate from EMS migrations so EMS schema files never touch system.*.

ALTER TABLE system.tenant_settings
    ADD COLUMN IF NOT EXISTS time_zone VARCHAR(64) NOT NULL DEFAULT 'Asia/Kolkata';
