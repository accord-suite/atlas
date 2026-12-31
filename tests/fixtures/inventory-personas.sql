-- Fictional records for a disposable development/test database only.
INSERT INTO org_units (id, name) VALUES
('10000000-0000-0000-0000-000000000001', 'Demo faculty'),
('10000000-0000-0000-0000-000000000002', 'Other demo faculty');

INSERT INTO users (id, display_name, external_subject_id) VALUES
('20000000-0000-0000-0000-000000000005', 'Demo IT analyst', 'analyst'),
('20000000-0000-0000-0000-000000000001', 'Demo administrator', 'admin'),
('20000000-0000-0000-0000-000000000002', 'Demo incident administrator', 'incident'),
('20000000-0000-0000-0000-000000000003', 'Demo service desk', 'desk'),
('20000000-0000-0000-0000-000000000004', 'Demo partner', 'partner');

UPDATE users SET email = 'partner@example.test', partner_outage_alerts = true
WHERE id = '20000000-0000-0000-0000-000000000004';

INSERT INTO groups (id, org_unit_id, name, can_create_nodes) VALUES
('30000000-0000-0000-0000-000000000001', '10000000-0000-0000-0000-000000000001', 'Demo creators', true),
('30000000-0000-0000-0000-000000000002', '10000000-0000-0000-0000-000000000001', 'Demo readers', false),
('30000000-0000-0000-0000-000000000003', '10000000-0000-0000-0000-000000000002', 'Other creators', true);

INSERT INTO group_members (group_id, user_id) VALUES
('30000000-0000-0000-0000-000000000001', '20000000-0000-0000-0000-000000000004'),
('30000000-0000-0000-0000-000000000002', '20000000-0000-0000-0000-000000000004');

INSERT INTO nodes (id, architecture_layer, node_kind, environment, lifecycle_stage, org_unit_id, name,
                   description, criticality_tier, visibility_tier, custom_attributes, created_at, updated_at) VALUES
('40000000-0000-0000-0000-000000000001', 2, 2, 1, 1, '10000000-0000-0000-0000-000000000001',
 'Demo restricted application', 'Private demo details', 1, 0, '{}', now(), now()),
('40000000-0000-0000-0000-000000000002', 2, 2, 1, 1, '10000000-0000-0000-0000-000000000001',
 'Demo internal application', 'Internal demo details', 1, 1, '{}', now(), now()),
('40000000-0000-0000-0000-000000000003', 2, 2, 1, 1, '10000000-0000-0000-0000-000000000001',
 'Demo public application', 'Public demo details', 1, 2, '{}', now(), now());

INSERT INTO node_group_permissions (node_id, group_id, access_level) VALUES
('40000000-0000-0000-0000-000000000001', '30000000-0000-0000-0000-000000000001', 1),
('40000000-0000-0000-0000-000000000001', '30000000-0000-0000-0000-000000000002', 3);
