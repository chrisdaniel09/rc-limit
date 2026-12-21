-- 015: Per-master management rights under the 'masters' module.
-- Idempotent: safe to run more than once.

INSERT INTO auth.rights (code, module, name, description) VALUES
    ('masters.lenders.manage',              'masters', 'Manage Lenders',              'Create and manage lenders'),
    ('masters.particular_types.manage',     'masters', 'Manage Line Item Types',      'Create and edit disbursal line item particular types'),
    ('masters.document_statuses.manage',    'masters', 'Manage Document Statuses',    'Create and edit post-disbursement document statuses'),
    ('masters.disbursed_to_options.manage', 'masters', 'Manage Disbursed-To Options', 'Create and manage lender disbursed-to options')
ON CONFLICT (code) DO NOTHING;

-- Ensure system roles (SuperAdmin) automatically receive the new rights
INSERT INTO auth.role_rights (role_id, right_id)
SELECT r.role_id, rt.right_id
FROM auth.roles r
CROSS JOIN auth.rights rt
WHERE r.is_system
  AND rt.code IN (
      'masters.lenders.manage',
      'masters.particular_types.manage',
      'masters.document_statuses.manage',
      'masters.disbursed_to_options.manage'
  )
  AND rt.is_active
ON CONFLICT DO NOTHING;
