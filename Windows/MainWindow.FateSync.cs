using Dalamud.Game.ClientState.Fates;
using iFate.Services;
namespace iFate.Windows;
public sealed partial class MainWindow
{
    internal bool IsFateSyncConfirmed(IFate fate)
    {
        if (!this.playerState.IsLoaded || this.objectTable.LocalPlayer is null) return false;
        var state = ClientInterop.GetFateSyncState();
        return FateLevelSyncPolicy.IsConfirmed(this.playerState.Level, this.playerState.EffectiveLevel,
            fate.MaxLevel, fate.FateId, state.Current, state.Synced);
    }

    internal bool TryEnsureFateSync(FateInteractionState interaction, IFate fate)
    {
        interaction.LevelSyncCompleted = this.IsFateSyncConfirmed(fate);
        if (interaction.LevelSyncCompleted) { interaction.LevelSyncAttempts = 0; return false; }
        if (!this.configuration.AutoLevelSyncAtFates || fate.StartTimeEpoch == 0
            || this.objectTable.LocalPlayer is not { IsDead: false }) return false;
        var state = ClientInterop.GetFateSyncState();
        if (state.Current != fate.FateId || fate.FateId == 0) return false;
        var now = DateTime.UtcNow;
        if ((now - interaction.LastLevelSyncAttemptUtc).TotalSeconds < FateLevelSyncPolicy.RetrySeconds(interaction.LevelSyncAttempts)) return false;
        interaction.LastLevelSyncAttemptUtc = now;
        if (this.IsMountedOrMounting() || this.IsInFlight() || this.IsDiving())
        {
            _ = this.TryDismount();
            return true;
        }
        interaction.LevelSyncAttempts++;
        var sent = ClientInterop.TrySyncToFate(fate.FateId);
        this.pluginLog?.Information("FATE sync request: fate={Fate}, attempt={Attempt}, dispatched={Sent}; awaiting client confirmation.", fate.FateId, interaction.LevelSyncAttempts, sent);
        this.SetRouteActionStatus($"Waiting for level sync at {interaction.FateName}.", new System.Numerics.Vector4(.95f,.82f,.42f,1));
        return sent;
    }
}
