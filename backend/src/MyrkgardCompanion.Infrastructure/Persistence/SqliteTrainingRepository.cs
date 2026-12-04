using System.Text.Json;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.Infrastructure.Persistence;

public sealed class SqliteTrainingRepository : ITrainingRepository
{
    private static readonly JsonSerializerOptions Json = new();
    private readonly SqliteCompanionDatabase _db;

    public SqliteTrainingRepository(SqliteCompanionDatabase db) => _db = db;

    public void SaveRun(TrainingRun run)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO training_runs (
                id, label, started_at_utc, target_duration_sec, actual_duration_ms,
                total_damage, dps, total_hits, crit_hits, back_hits, skills_json
            ) VALUES (
                $id, $label, $started, $targetSec, $actualMs,
                $dmg, $dps, $hits, $crits, $backs, $skills
            );
            """;
        cmd.Parameters.AddWithValue("$id", run.Id);
        cmd.Parameters.AddWithValue("$label", run.Label);
        cmd.Parameters.AddWithValue("$started", run.StartedAtUtc.ToString("O"));
        cmd.Parameters.AddWithValue("$targetSec", run.TargetDurationSeconds);
        cmd.Parameters.AddWithValue("$actualMs", run.ActualDurationMs);
        cmd.Parameters.AddWithValue("$dmg", run.TotalDamage);
        cmd.Parameters.AddWithValue("$dps", run.Dps);
        cmd.Parameters.AddWithValue("$hits", run.TotalHits);
        cmd.Parameters.AddWithValue("$crits", run.CritHits);
        cmd.Parameters.AddWithValue("$backs", run.BackHits);
        cmd.Parameters.AddWithValue("$skills", JsonSerializer.Serialize(run.Skills, Json));
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<TrainingRun> GetRecentRuns(int limit = 50)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, label, started_at_utc, target_duration_sec, actual_duration_ms,
                   total_damage, dps, total_hits, crit_hits, back_hits, skills_json
            FROM training_runs
            ORDER BY started_at_utc DESC
            LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 200));

        var list = new List<TrainingRun>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var skills = JsonSerializer.Deserialize<List<FightSkillRecord>>(reader.GetString(10), Json)
                         ?? new List<FightSkillRecord>();
            list.Add(new TrainingRun(
                reader.GetString(0),
                reader.GetString(1),
                DateTimeOffset.Parse(reader.GetString(2)),
                reader.GetInt32(3),
                reader.GetInt64(4),
                reader.GetInt64(5),
                reader.GetDouble(6),
                reader.GetInt32(7),
                reader.GetInt32(8),
                reader.GetInt32(9),
                skills));
        }
        return list;
    }

    public bool DeleteRun(string id)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM training_runs WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteNonQuery() > 0;
    }
}
