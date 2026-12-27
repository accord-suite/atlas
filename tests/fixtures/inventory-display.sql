-- Optional fictional display configuration for a disposable browser-test database.
INSERT INTO taxonomy_presets (id, code, name, version, is_built_in, is_active, created_at)
VALUES ('50000000-0000-0000-0000-000000000001', 'BROWSER_TEST', 'Browser fixture preset', '1', false, true, now()),
       ('50000000-0000-0000-0000-000000000002', 'FICTIONAL_GOVERNANCE', 'Fictional governance example', '1', false, false, now()),
       ('50000000-0000-0000-0000-000000000003', 'FICTIONAL_CAMPUS', 'Fictional campus example', '1', false, false, now());

INSERT INTO lookup_options (id, taxonomy_preset_id, option_group, code, display_name, sort_order, is_active)
VALUES ('80000000-0000-0000-0000-000000000001', '50000000-0000-0000-0000-000000000002',
        2, 'EXAMPLE-G1', 'Fictional governance tag', 0, true),
       ('80000000-0000-0000-0000-000000000002', '50000000-0000-0000-0000-000000000003',
        2, 'EXAMPLE-C1', 'Fictional campus tag', 0, true);

INSERT INTO ui_label_overrides (id, taxonomy_preset_id, entity_key, singular_label, plural_label)
VALUES ('60000000-0000-0000-0000-000000000001', '50000000-0000-0000-0000-000000000001',
        'BusinessApplication', 'Fictional application', 'Fictional applications');

INSERT INTO custom_field_definitions (id, target_node_kind, key, label, data_type, is_required, is_active)
VALUES ('70000000-0000-0000-0000-000000000001', 2, 'fictional_field', 'Fictional field', 2, false, true);

UPDATE nodes SET custom_attributes = '{"fictional_field":"Fictional value"}'
WHERE id = '40000000-0000-0000-0000-000000000001';
