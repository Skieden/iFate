namespace iFate.Services.Combat;

internal sealed class CombatActivationBlockFormattingService
{
    public bool TryBuildMessage(
        CombatActivationBlockReason reason,
        string engineName,
        string fateName,
        string backendNotSelectedMessage,
        out string message,
        string? waitingForLevelSyncMessage = null,
        string? waitingForNpcInteractionMessage = null)
    {
        switch (reason)
        {
            case CombatActivationBlockReason.None:
            case CombatActivationBlockReason.RetryWindow:
                message = string.Empty;
                return false;
            case CombatActivationBlockReason.MissingLiveFate:
                message = $"{engineName} is waiting for {fateName}; no live FATE object is available.";
                return true;
            case CombatActivationBlockReason.BackendNotSelected:
                message = backendNotSelectedMessage;
                return true;
            case CombatActivationBlockReason.BackendAlreadyActive:
                message = $"{engineName} is already active for {fateName}; skipping activation.";
                return true;
            case CombatActivationBlockReason.AnotherBackendActive:
                message = $"{engineName} cannot activate for {fateName}; another combat engine is active.";
                return true;
            case CombatActivationBlockReason.DialogOpen:
                message = $"{engineName} is waiting for {fateName}; a FATE dialog is still open.";
                return true;
            case CombatActivationBlockReason.WaitingForLevelSync:
                message = waitingForLevelSyncMessage ?? string.Empty;
                return !string.IsNullOrWhiteSpace(message);
            case CombatActivationBlockReason.WaitingForNpcInteraction:
                message = waitingForNpcInteractionMessage ?? string.Empty;
                return !string.IsNullOrWhiteSpace(message);
            default:
                message = string.Empty;
                return false;
        }
    }
}
