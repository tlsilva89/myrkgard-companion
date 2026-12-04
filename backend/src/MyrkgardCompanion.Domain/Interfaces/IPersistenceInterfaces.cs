using MyrkgardCompanion.Domain.Entities;

namespace MyrkgardCompanion.Domain.Interfaces;

public interface IFightHistoryRepository
{
    void SaveFight(FightRecord fight);
    IReadOnlyList<FightRecord> GetRecentFights(int limit = 100, string? search = null);
    bool DeleteFight(string id);
    PersonalBestRecord? GetPersonalBest(string targetKey);
    IReadOnlyList<PersonalBestRecord> GetAllPersonalBests();
    void UpsertPersonalBest(PersonalBestRecord record);
}

public interface ITrainingRepository
{
    void SaveRun(TrainingRun run);
    IReadOnlyList<TrainingRun> GetRecentRuns(int limit = 50);
    bool DeleteRun(string id);
}
