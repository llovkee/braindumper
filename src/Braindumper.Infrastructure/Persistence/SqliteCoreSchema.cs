namespace Braindumper.Infrastructure.Persistence;

internal static class SqliteCoreSchema
{
    public static IReadOnlyList<string> CoreStatements { get; } =
    [
        """
        CREATE TABLE IF NOT EXISTS thought_dumps (
            id TEXT PRIMARY KEY,
            client_generated_id TEXT NULL,
            raw_content TEXT NOT NULL,
            captured_at TEXT NOT NULL,
            source_channel TEXT NOT NULL,
            optional_self_reported_state INTEGER NULL,
            status INTEGER NOT NULL,
            retry_count INTEGER NOT NULL DEFAULT 0,
            error_message TEXT NULL,
            processed_at TEXT NULL
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS ix_thought_dumps_client_generated_id
            ON thought_dumps(client_generated_id)
            WHERE client_generated_id IS NOT NULL;
        """,
        """
        CREATE INDEX IF NOT EXISTS ix_thought_dumps_status_captured_at
            ON thought_dumps(status, captured_at);
        """,
        """
        CREATE TABLE IF NOT EXISTS thought_atoms (
            id TEXT PRIMARY KEY,
            source_dump_id TEXT NOT NULL REFERENCES thought_dumps(id) ON DELETE CASCADE,
            kind INTEGER NOT NULL,
            title TEXT NOT NULL,
            normalized_content TEXT NOT NULL,
            tags_json TEXT NOT NULL,
            emotional_valence REAL NOT NULL,
            arousal REAL NOT NULL,
            activation_friction INTEGER NOT NULL,
            required_energy INTEGER NOT NULL,
            urgency INTEGER NOT NULL,
            due_at TEXT NULL,
            micro_step TEXT NULL,
            mnemonic_cue TEXT NULL,
            lifecycle_state INTEGER NOT NULL,
            defer_count INTEGER NOT NULL DEFAULT 0,
            sm2_ease_factor REAL NULL,
            sm2_interval_days INTEGER NULL,
            sm2_repetitions INTEGER NULL,
            sm2_next_review_at TEXT NULL,
            sm2_last_reviewed_at TEXT NULL,
            vault_relative_path TEXT NULL,
            vault_anchor_id TEXT NULL,
            vault_content_hash TEXT NULL,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            completed_at TEXT NULL,
            deferred_until TEXT NULL
        );
        """,
        """
        CREATE INDEX IF NOT EXISTS ix_thought_atoms_source_dump_id
            ON thought_atoms(source_dump_id);
        """,
        """
        CREATE INDEX IF NOT EXISTS ix_thought_atoms_lifecycle_state
            ON thought_atoms(lifecycle_state, updated_at);
        """,
        """
        CREATE INDEX IF NOT EXISTS ix_thought_atoms_sm2_next_review_at
            ON thought_atoms(sm2_next_review_at)
            WHERE sm2_next_review_at IS NOT NULL;
        """,
        """
        CREATE VIRTUAL TABLE IF NOT EXISTS atoms_fts USING fts5(
            atom_id UNINDEXED,
            title,
            normalized_content,
            tags,
            micro_step,
            mnemonic_cue,
            tokenize = 'unicode61 remove_diacritics 2'
        );
        """,
        """
        CREATE TRIGGER IF NOT EXISTS trg_thought_atoms_ai
        AFTER INSERT ON thought_atoms
        BEGIN
            INSERT INTO atoms_fts(atom_id, title, normalized_content, tags, micro_step, mnemonic_cue)
            VALUES (
                NEW.id,
                NEW.title,
                NEW.normalized_content,
                NEW.tags_json,
                COALESCE(NEW.micro_step, ''),
                COALESCE(NEW.mnemonic_cue, '')
            );
        END;
        """,
        """
        CREATE TRIGGER IF NOT EXISTS trg_thought_atoms_au
        AFTER UPDATE ON thought_atoms
        BEGIN
            DELETE FROM atoms_fts WHERE atom_id = OLD.id;
            INSERT INTO atoms_fts(atom_id, title, normalized_content, tags, micro_step, mnemonic_cue)
            VALUES (
                NEW.id,
                NEW.title,
                NEW.normalized_content,
                NEW.tags_json,
                COALESCE(NEW.micro_step, ''),
                COALESCE(NEW.mnemonic_cue, '')
            );
        END;
        """,
        """
        CREATE TRIGGER IF NOT EXISTS trg_thought_atoms_ad
        AFTER DELETE ON thought_atoms
        BEGIN
            DELETE FROM atoms_fts WHERE atom_id = OLD.id;
        END;
        """,
        """
        CREATE TABLE IF NOT EXISTS atom_embeddings (
            atom_id TEXT PRIMARY KEY REFERENCES thought_atoms(id) ON DELETE CASCADE,
            model_name TEXT NOT NULL,
            dimensions INTEGER NOT NULL,
            vector_blob BLOB NOT NULL,
            updated_at TEXT NOT NULL
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS atom_links (
            id TEXT PRIMARY KEY,
            source_atom_id TEXT NOT NULL REFERENCES thought_atoms(id) ON DELETE CASCADE,
            target_atom_id TEXT NOT NULL REFERENCES thought_atoms(id) ON DELETE CASCADE,
            link_type INTEGER NOT NULL,
            confidence REAL NOT NULL,
            created_at TEXT NOT NULL
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS ix_atom_links_unique_edge
            ON atom_links(source_atom_id, target_atom_id, link_type);
        """,
        """
        CREATE INDEX IF NOT EXISTS ix_atom_links_target_atom_id
            ON atom_links(target_atom_id);
        """
    ];
}
