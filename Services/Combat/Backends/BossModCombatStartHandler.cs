using iFate.Services.Combat;

namespace iFate.Services.Combat.Backends;

internal sealed class BossModCombatStartHandler
{
    private readonly Func<(bool Known, string? Preset)> getActivePreset;
    private readonly Func<(bool Known, string? Preset)> getRotationPreset;
    private readonly Func<string, bool> setActivePreset;
    private readonly Func<string, bool> setRotationPreset;
    private readonly Func<bool> clearActivePreset;
    private readonly Func<bool> clearRotationPreset;

    public BossModCombatStartHandler(BossModIpcClient bossModIpc)
        : this(
            getActivePreset: () =>
            {
                var known = bossModIpc.TryGetActivePreset(out var preset);
                return (known, preset);
            },
            getRotationPreset: () =>
            {
                var known = bossModIpc.TryGetRotationPreset(out var preset);
                return (known, preset);
            },
            setActivePreset: bossModIpc.TrySetActivePreset,
            setRotationPreset: bossModIpc.TrySetRotationPreset,
            clearActivePreset: bossModIpc.TryClearActivePreset,
            clearRotationPreset: bossModIpc.TryClearRotationPreset)
    {
    }

    internal BossModCombatStartHandler(
        Func<(bool Known, string? Preset)> getActivePreset,
        Func<(bool Known, string? Preset)> getRotationPreset,
        Func<string, bool> setActivePreset,
        Func<string, bool> setRotationPreset,
        Func<bool>? clearActivePreset = null,
        Func<bool>? clearRotationPreset = null)
    {
        this.getActivePreset = getActivePreset;
        this.getRotationPreset = getRotationPreset;
        this.setActivePreset = setActivePreset;
        this.setRotationPreset = setRotationPreset;
        this.clearActivePreset = clearActivePreset ?? (() => setActivePreset(""));
        this.clearRotationPreset = clearRotationPreset ?? (() => setRotationPreset(""));
    }

    public BossModCombatStartResult TryStart(string fateName, string desiredPreset, string desiredRotationPreset)
    {
        var (originalPresetKnown, originalPreset) = this.getActivePreset();
        var (originalRotationPresetKnown, originalRotationPreset) = this.getRotationPreset();

        var presetReady = true;
        if (!string.IsNullOrWhiteSpace(desiredPreset)
            && !string.Equals(originalPreset, desiredPreset, StringComparison.OrdinalIgnoreCase))
        {
            presetReady = this.setActivePreset(desiredPreset);
        }

        var rotationPresetReady = true;
        if (!string.IsNullOrWhiteSpace(desiredRotationPreset)
            && !string.Equals(originalRotationPreset, desiredRotationPreset, StringComparison.OrdinalIgnoreCase))
        {
            rotationPresetReady = this.setRotationPreset(desiredRotationPreset);
        }

        if (!presetReady || !rotationPresetReady)
        {
            if (originalPresetKnown && !string.IsNullOrWhiteSpace(desiredPreset)
                && !string.Equals(originalPreset, desiredPreset, StringComparison.OrdinalIgnoreCase))
                _ = string.IsNullOrEmpty(originalPreset) ? this.clearActivePreset() : this.setActivePreset(originalPreset);
            if (originalRotationPresetKnown && !string.IsNullOrWhiteSpace(desiredRotationPreset)
                && !string.Equals(originalRotationPreset, desiredRotationPreset, StringComparison.OrdinalIgnoreCase))
                _ = string.IsNullOrEmpty(originalRotationPreset) ? this.clearRotationPreset() : this.setRotationPreset(originalRotationPreset);
            return new BossModCombatStartResult(
                Started: false,
                FailureMessage: $"BossMod handoff failed for {fateName}; preset '{(string.IsNullOrWhiteSpace(desiredPreset) ? "<keep current>" : desiredPreset)}' ready={presetReady}, rotation preset '{(string.IsNullOrWhiteSpace(desiredRotationPreset) ? "<keep current>" : desiredRotationPreset)}' ready={rotationPresetReady}.",
                OriginalPresetKnown: originalPresetKnown,
                OriginalPresetName: originalPreset ?? string.Empty,
                OriginalRotationPresetKnown: originalRotationPresetKnown,
                OriginalRotationPresetName: originalRotationPreset ?? string.Empty,
                DesiredPresetName: desiredPreset,
                DesiredRotationPresetName: desiredRotationPreset,
                RouteStatusMessage: string.Empty);
        }

        var routeStatusMessage = string.IsNullOrWhiteSpace(desiredPreset)
            ? string.IsNullOrWhiteSpace(desiredRotationPreset)
                ? $"BossMod is handling combat for {fateName}."
                : $"BossMod is handling combat for {fateName} with rotation preset {desiredRotationPreset}."
            : string.IsNullOrWhiteSpace(desiredRotationPreset)
                ? $"BossMod is handling combat for {fateName} via {desiredPreset}."
                : $"BossMod is handling combat for {fateName} via {desiredPreset} + {desiredRotationPreset}.";

        return new BossModCombatStartResult(
            Started: true,
            FailureMessage: string.Empty,
            OriginalPresetKnown: originalPresetKnown,
            OriginalPresetName: originalPreset ?? string.Empty,
            OriginalRotationPresetKnown: originalRotationPresetKnown,
            OriginalRotationPresetName: originalRotationPreset ?? string.Empty,
            DesiredPresetName: desiredPreset,
            DesiredRotationPresetName: desiredRotationPreset,
            RouteStatusMessage: routeStatusMessage);
    }
}

internal sealed record BossModCombatStartResult(
    bool Started,
    string FailureMessage,
    bool OriginalPresetKnown,
    string OriginalPresetName,
    bool OriginalRotationPresetKnown,
    string OriginalRotationPresetName,
    string DesiredPresetName,
    string DesiredRotationPresetName,
    string RouteStatusMessage);
