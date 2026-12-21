-- 014: Lead vehicle details table (1:1 companion to leads.leads for vehicle products)
-- and per-entity import/export rights for Leads.
-- Idempotent: safe to run more than once.

CREATE TABLE IF NOT EXISTS leads.lead_vehicle_details (
    lead_id               UUID         PRIMARY KEY REFERENCES leads.leads(lead_id) ON DELETE CASCADE,
    tenant_id             UUID         NOT NULL,
    vehicle_class         VARCHAR(100),
    financer_name         VARCHAR(150),
    vehicle_maker_name    VARCHAR(150),
    vehicle_model_name    VARCHAR(150),
    vehicle_purchased_on  DATE,
    year_of_manufacture   INT,
    insurance_upto        DATE,
    created_at            TIMESTAMPTZ  NOT NULL DEFAULT now(),
    updated_at            TIMESTAMPTZ
);

CREATE INDEX IF NOT EXISTS idx_lead_vehicle_details_tenant
    ON leads.lead_vehicle_details(tenant_id);

CREATE INDEX IF NOT EXISTS idx_lead_vehicle_details_insurance_upto
    ON leads.lead_vehicle_details(tenant_id, insurance_upto)
    WHERE insurance_upto IS NOT NULL;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'app_user') THEN
        GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE leads.lead_vehicle_details TO app_user;
    END IF;
END
$$;

-- Rights for Masters -> Import / Export (Leads)
INSERT INTO auth.rights (code, module, name, description) VALUES
    ('leads.import', 'leads', 'Import Leads', 'Bulk import leads from Excel spreadsheets'),
    ('leads.export', 'leads', 'Export Leads', 'Export leads data to Excel spreadsheets')
ON CONFLICT (code) DO NOTHING;

-- Ensure system roles (SuperAdmin) automatically receive the new rights
INSERT INTO auth.role_rights (role_id, right_id)
SELECT r.role_id, rt.right_id
FROM auth.roles r
CROSS JOIN auth.rights rt
WHERE r.is_system AND rt.code IN ('leads.import', 'leads.export') AND rt.is_active
ON CONFLICT DO NOTHING;
