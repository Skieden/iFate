namespace iFate.Services.Combat.Backends;

internal sealed class NativeCombatStartHandler
{
    private readonly Func<string?> getCurrentProfileLabel;

    public NativeCombatStartHandler(Func<string?> getCurrentProfileLabel)
    {
        this.getCurrentProfileLabel = getCurrentProfileLabel;
    }

    public NativeCombatStartResult TryStart()
    {
        var profileLabel = this.getCurrentProfileLabel()?.Trim();
        if (string.IsNullOrWhiteSpace(profileLabel))
        {
            return new NativeCombatStartResult(
                Started: false,
                ProfileLabel: string.Empty,
                FailureMessage: "iFate Internal has no supported action profile for the current job yet.");
        }

        return new NativeCombatStartResult(
            Started: true,
            ProfileLabel: profileLabel,
            FailureMessage: string.Empty);
    }
}

internal sealed record NativeCombatStartResult(
    bool Started,
    string ProfileLabel,
    string FailureMessage);
