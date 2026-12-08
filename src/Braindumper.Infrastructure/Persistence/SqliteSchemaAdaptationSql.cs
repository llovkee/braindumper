namespace Braindumper.Infrastructure.Persistence;

internal static class SqliteSchemaAdaptationSql
{
    public static IReadOnlyList<string> Statements { get; } =
    [
        """
        CREATE TABLE IF NOT EXISTS adaptation_rules (
            id TEXT PRIMARY KEY,
            name TEXT NOT NULL UNIQUE COLLATE NOCASE,
            trigger_description TEXT NOT NULL,
            instructions TEXT NOT NULL,
            version INTEGER NOT NULL,
            is_enabled INTEGER NOT NULL,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            approved_at TEXT NULL
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS adaptation_rule_versions (
            id TEXT PRIMARY KEY,
            rule_id TEXT NOT NULL REFERENCES adaptation_rules(id) ON DELETE CASCADE,
            version INTEGER NOT NULL,
            name TEXT NOT NULL,
            trigger_description TEXT NOT NULL,
            instructions TEXT NOT NULL,
            change_summary TEXT NOT NULL,
            created_at TEXT NOT NULL,
            approved_by_user INTEGER NOT NULL
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS ix_adaptation_rule_versions_rule_version
            ON adaptation_rule_versions(rule_id, version);
        """,
        """
        CREATE TABLE IF NOT EXISTS behavioral_events (
            id TEXT PRIMARY KEY,
            event_type INTEGER NOT NULL,
            occurred_at TEXT NOT NULL,
            related_entity_id TEXT NULL,
            payload_json TEXT NOT NULL
        );
        """,
        """
        CREATE INDEX IF NOT EXISTS ix_behavioral_events_occurred_at
            ON behavioral_events(occurred_at DESC);
        """,
        """
        CREATE TABLE IF NOT EXISTS inferred_traits (
            id TEXT PRIMARY KEY,
            trait_key TEXT NOT NULL UNIQUE COLLATE NOCASE,
            trait_value TEXT NOT NULL,
            confidence REAL NOT NULL,
            evidence_summary TEXT NOT NULL,
            override_state INTEGER NOT NULL,
            updated_at TEXT NOT NULL
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS cognitive_states (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            energy_level INTEGER NOT NULL,
            overload_score REAL NOT NULL,
            focus_mode INTEGER NOT NULL,
            updated_at TEXT NOT NULL,
            source INTEGER NOT NULL
        );
        """,
        """
        CREATE INDEX IF NOT EXISTS ix_cognitive_states_updated_at
            ON cognitive_states(updated_at DESC, id DESC);
        """,
        """
        CREATE TABLE IF NOT EXISTS action_proposals (
            id TEXT PRIMARY KEY,
            source_atom_id TEXT NULL REFERENCES thought_atoms(id) ON DELETE SET NULL,
            action_type INTEGER NOT NULL,
            effective_autonomy INTEGER NOT NULL,
            status INTEGER NOT NULL,
            payload_json TEXT NOT NULL,
            human_summary TEXT NOT NULL,
            diff_preview TEXT NULL,
            reason TEXT NOT NULL,
            execution_result_json TEXT NULL,
            error_message TEXT NULL,
            created_at TEXT NOT NULL,
            resolved_at TEXT NULL,
            executed_at TEXT NULL
        );
        """,
        """
        CREATE INDEX IF NOT EXISTS ix_action_proposals_status_created_at
            ON action_proposals(status, created_at DESC);
        """,
        """
        CREATE INDEX IF NOT EXISTS ix_action_proposals_source_atom_id
            ON action_proposals(source_atom_id)
            WHERE source_atom_id IS NOT NULL;
        """,
        """
        CREATE TABLE IF NOT EXISTS autonomy_policies (
            action_type INTEGER PRIMARY KEY,
            level INTEGER NOT NULL,
            updated_at TEXT NOT NULL,
            approval_count INTEGER NOT NULL DEFAULT 0,
            rejection_count INTEGER NOT NULL DEFAULT 0,
            suggested_upgrade_available INTEGER NOT NULL DEFAULT 0
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS push_subscriptions (
            id TEXT PRIMARY KEY,
            endpoint TEXT NOT NULL UNIQUE,
            p256dh TEXT NOT NULL,
            auth TEXT NOT NULL,
            user_agent TEXT NULL,
            created_at TEXT NOT NULL
        );
        """
    ];
}
