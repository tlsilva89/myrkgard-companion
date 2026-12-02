using Microsoft.Data.Sqlite;
using MyrkgardCompanion.Application.Common;

namespace MyrkgardCompanion.Infrastructure.Persistence;

/// <summary>
/// Banco SQLite local do Myrkgard Companion (modo WAL, migrações idempotentes na inicialização).
/// Guarda histórico de lutas, recordes pessoais (PB) e sessões de treino A/B.
/// </summary>
public sealed class SqliteCompanionDatabase
{
    public SqliteCompanionDatabase(CompanionOptions options)
    {
        DatabasePath = options.DatabasePath;
        var dir = Path.GetDirectoryName(DatabasePath);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        ConnectionString = new SqliteConnectionStringBuilder { DataSource = DatabasePath }.ToString();
        EnsureSchema();
    }

    public string DatabasePath { get; }
    public string ConnectionString { get; }

    public SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        return conn;
    }

    private void EnsureSchema()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode = WAL;

            CREATE TABLE IF NOT EXISTS fights (
                id TEXT PRIMARY KEY,
                started_at_utc TEXT NOT NULL,
                duration_ms INTEGER NOT NULL,
                target_name TEXT NOT NULL,
                target_npc_id INTEGER NULL,
                is_boss INTEGER NOT NULL,
                is_demo INTEGER NOT NULL,
                total_group_damage INTEGER NOT NULL,
                group_dps REAL NOT NULL,
                local_player_dps REAL NOT NULL,
                local_player_damage INTEGER NOT NULL,
                is_new_pb INTEGER NOT NULL,
                participants_json TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_fights_started ON fights (started_at_utc DESC);

            CREATE TABLE IF NOT EXISTS personal_bests (
                target_key TEXT PRIMARY KEY,
                target_name TEXT NOT NULL,
                job INTEGER NOT NULL,
                best_dps REAL NOT NULL,
                best_damage INTEGER NOT NULL,
                duration_ms INTEGER NOT NULL,
                achieved_at_utc TEXT NOT NULL,
                fight_id TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS training_runs (
                id TEXT PRIMARY KEY,
                label TEXT NOT NULL,
                started_at_utc TEXT NOT NULL,
                target_duration_sec INTEGER NOT NULL,
                actual_duration_ms INTEGER NOT NULL,
                total_damage INTEGER NOT NULL,
                dps REAL NOT NULL,
                total_hits INTEGER NOT NULL,
                crit_hits INTEGER NOT NULL,
                back_hits INTEGER NOT NULL,
                skills_json TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_training_started ON training_runs (started_at_utc DESC);
            """;
        cmd.ExecuteNonQuery();
    }
}
