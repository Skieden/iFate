using Dalamud.Game.ClientState.Fates;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly HashSet<string> fateObstacleBlacklist = [];
    private string fateObstacleAttempt = "";
    private string fateObstacleStatus = "Optional standard BossMod maps: temporary, maximum 80m radius; rejected locations are skipped for this session.";
    private BossModObstacleJob? fateObstacleJob;

    private void ReleaseFateObstacleMap()
    {
        if (this.fateObstacleJob is { } job) this.bossModIpc.ClearObstacleMap(job);
        this.fateObstacleJob = null;
    }

    private void TryGenerateFateObstacleMap(FateInteractionState state, IFate live)
    {
        if (!this.configuration.FarmingRun.GenerateBossModObstacleMaps || !state.BossModCombatActive) return;
        var location = $"{state.TerritoryTypeRowId}:{live.FateId}";
        if (this.fateObstacleAttempt == state.FateKey || this.fateObstacleBlacklist.Contains(location)) return;
        this.fateObstacleAttempt = state.FateKey;
        this.ReleaseFateObstacleMap();
        // One public generation request and one task continuation. No generation-status polling.
        if (!this.bossModIpc.GenerateObstacleMap(live.Position, 80, out var job) || job is null)
        { this.fateObstacleStatus = "Map API/completion observer unavailable or another map is owned elsewhere; continuing with normal navigation."; return; }
        this.fateObstacleJob = job;
        this.fateObstacleStatus = "Generating a temporary BossMod obstacle map.";
        _ = this.CompleteFateObstacleMapAsync(job, state, location, this.playerState.ContentId);
    }

    private async Task CompleteFateObstacleMapAsync(BossModObstacleJob job, FateInteractionState state, string location, ulong character)
    {
        var failed = false;
        try { await job.Completion.WaitAsync(this.backgroundLifetime.Token); }
        catch (OperationCanceledException) when (this.backgroundLifetime.IsCancellationRequested) { return; }
        catch (Exception ex) { failed = true; this.pluginLog.Warning(ex, "BossMod obstacle generation failed."); }
        try
        {
            await this.framework.RunOnTick(() =>
            {
                if (this.disposed) return;
                if (!ReferenceEquals(this.fateObstacleJob, job) || !ReferenceEquals(this.activeFateInteraction, state)
                    || !state.BossModCombatActive || character != this.playerState.ContentId
                    || this.clientState.TerritoryType != state.TerritoryTypeRowId || !this.configuration.FarmingRun.GenerateBossModObstacleMaps)
                { this.bossModIpc.ClearObstacleMap(job); return; }
                if (failed || !this.bossModIpc.IsObstacleMapGood(job))
                {
                    this.fateObstacleBlacklist.Add(location); this.ReleaseFateObstacleMap();
                    this.fateObstacleStatus = $"Rejected obstacle map at {location}; {this.fateObstacleBlacklist.Count} locations skipped this session. Normal navigation continues.";
                }
                else this.fateObstacleStatus = "Temporary BossMod obstacle map passed connectivity and fragmentation checks.";
            }, cancellationToken: this.backgroundLifetime.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { this.pluginLog.Warning(ex, "Obstacle-map completion handling failed."); }
    }
}
