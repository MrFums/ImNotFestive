using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Config;

namespace ImNotFestive;

// Runs just before PostDbLoad reads the seasonal config (GameCallbacks, OnLoadOrder.GameCallbacks).
// Only flags are changed, so the weather season is untouched.
[Injectable(TypePriority = OnLoadOrder.GameCallbacks - 1)]
public class ImNotFestiveLoad(
    ISptLogger<ImNotFestiveLoad> logger,
    SeasonalEventConfig seasonalEventConfig) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        seasonalEventConfig.EnableSeasonalEventDetection = false;
        foreach (var seasonalEvent in seasonalEventConfig.Events)
        {
            seasonalEvent.Enabled = false;
        }

        logger.Success($"[ImNotFestive] Seasonal events off: {seasonalEventConfig.Events.Count} event(s) disabled.");
        return Task.CompletedTask;
    }
}
