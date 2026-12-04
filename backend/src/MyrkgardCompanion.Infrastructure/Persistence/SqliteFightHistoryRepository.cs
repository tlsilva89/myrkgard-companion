using System.Text.Json;
using Microsoft.Data.Sqlite;
using MyrkgardCompanion.Domain.Entities;
using MyrkgardCompanion.Domain.Enums;
using MyrkgardCompanion.Domain.Interfaces;

namespace MyrkgardCompanion.Infrastructure.Persistence;

public sealed class SqliteFightHistoryRepository : IFightHistoryRepository
{
    private static readonly JsonSerializerOptions Json = new();
    private readonly SqliteCompanionDatabase _db;

    public SqliteFightHistoryRepository(SqliteCompanionDatabase db) => _db = db;

    public void SaveFight(FightRecord fight)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO fights (
                id, started_at_utc, duration_ms, target_name, target_npc_id,
                is_boss, is_demo, total_group_damage, group_dps,
                local_player_dps, local_player_damage, is_new_pb, participants_json
            ) VALUES (
                $id, $started, $dur, $target, $npc,
                $boss, $demo, $totalDmg, $groupDps,
                $localDps, $localDmg, $pb, $participants
            );
            """;
        cmd.Parameters.AddWithValue("$id", fight.Id);
        cmd.Parameters.AddWithValue("$started", fight.StartedAtUtc.ToString("O"));
        cmd.Parameters.AddWithValue("$dur", fight.DurationMs);
        cmd.Parameters.AddWithValue("$target", fight.TargetName);
        cmd.Parameters.AddWithValue("$npc", (object?)fight.TargetNpcId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$boss", fight.IsBoss ? 1 : 0);
        cmd.Parameters.AddWithValue("$demo", fight.IsDemo ? 1 : 0);
        cmd.Parameters.AddWithValue("$totalDmg", fight.TotalGroupDamage);
        cmd.Parameters.AddWithValue("$groupDps", fight.GroupDps);
        cmd.Parameters.AddWithValue("$localDps", fight.LocalPlayerDps);
        cmd.Parameters.AddWithValue("$localDmg", fight.LocalPlayerDamage);
        cmd.Parameters.AddWithValue("$pb", fight.IsNewPersonalBest ? 1 : 0);
        cmd.Parameters.AddWithValue("$participants", JsonSerializer.Serialize(fight.Participants, Json));
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<FightRecord> GetRecentFights(int limit = 100, string? search = null)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        var hasSearch = !string.IsNullOrWhiteSpace(search);
        cmd.CommandText = hasSearch
            ? """
              SELECT id, started_at_utc, duration_ms, target_name, target_npc_id,
                     is_boss, is_demo, total_group_damage, group_dps,
                     local_player_dps, local_player_damage, is_new_pb, participants_json
              FROM fights
              WHERE target_name LIKE $q OR participants_json LIKE $q
              ORDER BY started_at_utc DESC
              LIMIT $limit;
              """
            : """
              SELECT id, started_at_utc, duration_ms, target_name, target_npc_id,
                     is_boss, is_demo, total_group_damage, group_dps,
                     local_player_dps, local_player_damage, is_new_pb, participants_json
              FROM fights
              ORDER BY started_at_utc DESC
              LIMIT $limit;
              """;
        if (hasSearch) cmd.Parameters.AddWithValue("$q", $"%{search!.Trim()}%");
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 500));

        var list = new List<FightRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var participants = JsonSerializer.Deserialize<List<FightParticipantRecord>>(reader.GetString(12), Json)
                               ?? new List<FightParticipantRecord>();
            list.Add(new FightRecord(
                reader.GetString(0),
                DateTimeOffset.Parse(reader.GetString(1)),
                reader.GetInt64(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetInt32(4),
                reader.GetInt32(5) != 0,
                reader.GetInt32(6) != 0,
                reader.GetInt64(7),
                reader.GetDouble(8),
                reader.GetDouble(9),
                reader.GetInt64(10),
                reader.GetInt32(11) != 0,
                participants));
        }
        return list;
    }

    public bool DeleteFight(string id)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM fights WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    public PersonalBestRecord? GetPersonalBest(string targetKey)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT target_key, target_name, job, best_dps, best_damage, duration_ms, achieved_at_utc, fight_id
            FROM personal_bests WHERE target_key = $key;
            """;
        cmd.Parameters.AddWithValue("$key", targetKey);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadPb(reader) : null;
    }

    public IReadOnlyList<PersonalBestRecord> GetAllPersonalBests()
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT target_key, target_name, job, best_dps, best_damage, duration_ms, achieved_at_utc, fight_id
            FROM personal_bests ORDER BY best_dps DESC;
            """;
        var list = new List<PersonalBestRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) list.Add(ReadPb(reader));
        return list;
    }

    public void UpsertPersonalBest(PersonalBestRecord record)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO personal_bests (
                target_key, target_name, job, best_dps, best_damage, duration_ms, achieved_at_utc, fight_id
            ) VALUES (
                $key, $name, $job, $dps, $dmg, $dur, $at, $fid
            );
            """;
        cmd.Parameters.AddWithValue("$key", record.TargetKey);
        cmd.Parameters.AddWithValue("$name", record.TargetName);
        cmd.Parameters.AddWithValue("$job", (int)record.Job);
        cmd.Parameters.AddWithValue("$dps", record.BestDps);
        cmd.Parameters.AddWithValue("$dmg", record.BestDamage);
        cmd.Parameters.AddWithValue("$dur", record.DurationMs);
        cmd.Parameters.AddWithValue("$at", record.AchievedAtUtc.ToString("O"));
        cmd.Parameters.AddWithValue("$fid", record.FightId);
        cmd.ExecuteNonQuery();
    }

    private static PersonalBestRecord ReadPb(SqliteDataReader r) => new(
        r.GetString(0),
        r.GetString(1),
        (JobClass)r.GetInt32(2),
        r.GetDouble(3),
        r.GetInt64(4),
        r.GetInt64(5),
        DateTimeOffset.Parse(r.GetString(6)),
        r.GetString(7));
}
