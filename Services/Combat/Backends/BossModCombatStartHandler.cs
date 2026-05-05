using iFate.Services.Combat;

namespace iFate.Services.Combat.Backends;

internal sealed class BossModCombatStartHandler
{
    private readonly Func<(bool Known, string? Preset)> getActivePreset;
    private readonly Func<(bool Known, string? Preset)> getAiPreset;
    private readonly Func<string, bool> setActivePreset;
    private readonly Func<string, bool> setAiPreset;

    public BossModCombatStartHandler(BossModIpcClient bossModIpc)
        : this(
            getActivePreset: () =>
            {
                var known = bossModIpc.TryGetActivePreset(out var preset);
                return (known, preset);
            },
            getAiPreset: () =>
            {
                var known = bossModIpc.TryGetAiPreset(out var preset);
                return (known, preset);
            },
            setActivePreset: bossModIpc.TrySetActivePreset,
            setAiPreset: bossModIpc.TrySetAiPreset)
    {
    }

    internal BossModCombatStartHandler(
        Func<(bool Known, string? Preset)> getActivePreset,
        Func<(bool Known, string? Preset)> getAiPreset,
        Func<string, bool> setActivePreset,
        Func<string, bool> setAiPreset)
    {
        this.getActivePreset = getActivePreset;
        this.getAiPreset = getAiPreset;
        this.setActivePreset = setActivePreset;
        this.setAiPreset = setAiPreset;
    }

    public BossModCombatStartResult TryStart(string fateName, string desiredPreset, string desiredAiPreset)
    {
        var (originalPresetKnown, originalPreset) = this.getActivePreset();
        var (originalAiPresetKnown, originalAiPreset) = this.getAiPreset();

        var presetReady = true;
        if (!string.IsNullOrWhiteSpace(desiredPreset)
            && !string.Equals(originalPreset, desiredPreset, StringComparison.OrdinalIgnoreCase))
        {
            presetReady = this.setActivePreset(desiredPreset);
        }

        var aiReady = true;
        if (!string.IsNullOrWhiteSpace(desiredAiPreset)
            && !string.Equals(originalAiPreset, desiredAiPreset, StringComparison.OrdinalIgnoreCase))
        {
            aiReady = this.setAiPreset(desiredAiPreset);
        }

        if (!presetReady || !aiReady)
        {
            return new BossModCombatStartResult(
                Started: false,
                FailureMessage: $"BossMod Reborn handoff failed for {fateName}; preset '{(string.IsNullOrWhiteSpace(desiredPreset) ? "<keep current>" : desiredPreset)}' ready={presetReady}, ai preset '{(string.IsNullOrWhiteSpace(desiredAiPreset) ? "<keep current>" : desiredAiPreset)}' ready={aiReady}.",
                OriginalPresetKnown: originalPresetKnown,
                OriginalPresetName: originalPreset ?? string.Empty,
                OriginalAiPresetKnown: originalAiPresetKnown,
                OriginalAiPresetName: originalAiPreset ?? string.Empty,
                DesiredPresetName: desiredPreset,
                DesiredAiPresetName: desiredAiPreset,
                RouteStatusMessage: string.Empty);
        }

        var routeStatusMessage = string.IsNullOrWhiteSpace(desiredPreset)
            ? string.IsNullOrWhiteSpace(desiredAiPreset)
                ? $"BossMod Reborn is handling combat for {fateName}."
                : $"BossMod Reborn is handling combat for {fateName} with AI preset {desiredAiPreset}."
            : string.IsNullOrWhiteSpace(desiredAiPreset)
                ? $"BossMod Reborn is handling combat for {fateName} via {desiredPreset}."
                : $"BossMod Reborn is handling combat for {fateName} via {desiredPreset} + {desiredAiPreset}.";

        return new BossModCombatStartResult(
            Started: true,
            FailureMessage: string.Empty,
            OriginalPresetKnown: originalPresetKnown,
            OriginalPresetName: originalPreset ?? string.Empty,
            OriginalAiPresetKnown: originalAiPresetKnown,
            OriginalAiPresetName: originalAiPreset ?? string.Empty,
            DesiredPresetName: desiredPreset,
            DesiredAiPresetName: desiredAiPreset,
            RouteStatusMessage: routeStatusMessage);
    }
}

internal sealed record BossModCombatStartResult(
    bool Started,
    string FailureMessage,
    bool OriginalPresetKnown,
    string OriginalPresetName,
    bool OriginalAiPresetKnown,
    string OriginalAiPresetName,
    string DesiredPresetName,
    string DesiredAiPresetName,
    string RouteStatusMessage);