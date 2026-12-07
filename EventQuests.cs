using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;

namespace ImNotFestive;

// Runs after SaveCallbacks so profiles are loaded.
[Injectable(TypePriority = OnLoadOrder.SaveCallbacks + 1)]
public class ImNotFestiveEventQuests(
    ISptLogger<ImNotFestiveEventQuests> logger,
    TemplateTable templateTable,
    QuestConfig questConfig,
    SaveServer saveServer) : IOnLoad
{
    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var eventQuestIds = HideFollowUpQuests();

        var removed = 0;
        foreach (var (sessionId, profile) in saveServer.GetProfiles())
        {
            // SPT won't save a profile it marked invalid, so leave it alone.
            if (saveServer.IsProfileInvalidOrUnloadable(sessionId))
            {
                continue;
            }

            var changed = RemoveEventQuests(profile.CharacterData?.PmcData, eventQuestIds)
                + RemoveEventQuests(profile.CharacterData?.ScavData, eventQuestIds);
            if (changed == 0)
            {
                continue;
            }

            removed += changed;
            await saveServer.SaveProfileAsync(sessionId, cancellationToken);
        }

        logger.Success($"[ImNotFestive] {eventQuestIds.Count} event quest(s) hidden, {removed} removed from profiles.");
    }

    // SPT 4.1 only listed the first quest of each Halloween/Christmas chain as an event quest.
    // Add every quest unlocked by one, so SPT hides those too. (SPT 5.0 lists whole chains, so this finds nothing there.)
    private HashSet<MongoId> HideFollowUpQuests()
    {
        var eventQuests = questConfig.EventQuests;
        var ids = eventQuests
            .Where(kv => kv.Value.Season is SeasonalEventType.Halloween or SeasonalEventType.Christmas or SeasonalEventType.Scourge)
            .Select(kv => kv.Key)
            .ToHashSet();

        bool added;
        do
        {
            added = false;
            foreach (var quest in templateTable.Quests.Values)
            {
                if (ids.Contains(quest.Id))
                {
                    continue;
                }

                var parentIds = PrerequisiteQuests(quest).Where(ids.Contains).ToList();
                if (parentIds.Count == 0)
                {
                    continue;
                }

                var parent = eventQuests[parentIds[0]];
                eventQuests.TryAdd(quest.Id, new EventQuestData
                {
                    Name = EnglishName(quest),
                    Season = parent.Season,
                    StartTimestamp = parent.StartTimestamp,
                    EndTimestamp = parent.EndTimestamp,
                    Yearly = parent.Yearly
                });
                ids.Add(quest.Id);
                added = true;
            }
        } while (added);

        return ids;
    }

    // SPT 5.0 quests have no QuestName. The name is in the quest's own localization, when it has one.
    private static string EnglishName(SPTarkov.Server.Core.Models.Eft.Common.Tables.Quest quest)
    {
        if (quest.Localization?.TryGetValue("en", out var en) == true
            && en.TryGetValue($"{quest.Id} name", out var name)
            && !string.IsNullOrEmpty(name))
        {
            return name;
        }

        return quest.Id.ToString();
    }

    private static IEnumerable<MongoId> PrerequisiteQuests(SPTarkov.Server.Core.Models.Eft.Common.Tables.Quest quest)
    {
        foreach (var condition in quest.Conditions.AvailableForStart ?? [])
        {
            if (condition.ConditionType != "Quest" || condition.Target is null)
            {
                continue;
            }

            var targets = condition.Target.List ?? (condition.Target.Item is null ? [] : [condition.Target.Item]);
            foreach (var target in targets)
            {
                if (MongoId.IsValidMongoId(target))
                {
                    yield return new MongoId(target);
                }
            }
        }
    }

    // Drops unfinished event quests and their progress counters. Completed ones are kept.
    private static int RemoveEventQuests(PmcData? character, HashSet<MongoId> eventQuestIds)
    {
        if (character?.Quests is null)
        {
            return 0;
        }

        var toRemove = character.Quests
            .Where(q => eventQuestIds.Contains(q.QId) && q.Status != QuestStatusEnum.Success)
            .Select(q => q.QId)
            .ToHashSet();
        if (toRemove.Count == 0)
        {
            return 0;
        }

        character.Quests.RemoveAll(q => toRemove.Contains(q.QId));

        if (character.TaskConditionCounters is not null)
        {
            foreach (var (counterId, counter) in character.TaskConditionCounters.ToList())
            {
                if (counter.SourceId is { } sourceId && toRemove.Contains(sourceId))
                {
                    character.TaskConditionCounters.Remove(counterId);
                }
            }
        }

        return toRemove.Count;
    }
}
