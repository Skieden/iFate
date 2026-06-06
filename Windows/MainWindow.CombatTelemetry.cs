using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    internal void AppendCombatBackendTelemetry(
        FateInteractionState interaction,
        string backendKey,
        string stage,
        bool success,
        string? detail = null)
    {
        try
        {
            var jobId = this.objectTable.LocalPlayer?.ClassJob.RowId ?? 0;
            var args = new object?[]
            {
                new
                {
                    interaction.FateKey,
                    interaction.FateName,
                    interaction.TerritoryTypeRowId,
                    JobId = jobId,
                    Behavior = interaction.Behavior.ToString(),
                    Stage = stage,
                },
            };
            IpcTelemetry.Append($"Combat.{backendKey}.{stage}", args, detail, success);
        }
        catch
        {
        }
    }

    internal void AppendCombatBackendStopTelemetry(
        FateInteractionState interaction,
        string backendKey,
        DateTime activatedUtc,
        bool clearInteraction,
        string? statusMessage)
    {
        this.AppendCombatBackendTelemetry(
            interaction,
            backendKey,
            stage: "Stop",
            success: true,
            detail: this.combatTelemetryDetail.BuildStopDetail(activatedUtc, clearInteraction, statusMessage));
    }
}
