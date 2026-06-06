using System;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    internal FateInteractionState? activeFateInteraction
    {
        get => this.fateContext.ActiveInteraction;
        set
        {
            if (value is null)
            {
                this.fateContext.Clear();
            }
            else
            {
                this.fateContext.Arm(value);
            }
        }
    }

    internal Services.FateAutomationService FateAutomation => this.automationServices?.FateAutomation ?? throw new InvalidOperationException("FATE automation has not been bound.");

    internal FateInteractionContext fateContext => this.FateAutomation.fateContext;

    internal void ProcessFateInteractionAutomation()
    {
        this.FateAutomation.ProcessFateInteractionAutomation();
    }

    internal bool BeginFateInteractionAutomation(MovementAutomationService.ActiveArrivalState arrival)
    {
        return this.FateAutomation.BeginFateInteractionAutomation(arrival);
    }

    internal bool IsAnyFateDialogOpen()
    {
        return this.FateAutomation.IsAnyFateDialogOpen();
    }

    internal bool TryHandleFateYesNoPrompt(Vector3 playerPosition)
    {
        return this.FateAutomation.TryHandleFateYesNoPrompt(playerPosition);
    }

    internal bool TryHandleFateSelectStringPrompt(Vector3 playerPosition)
    {
        return this.FateAutomation.TryHandleFateSelectStringPrompt(playerPosition);
    }

    internal bool TryHandleFateSelectIconStringPrompt(Vector3 playerPosition)
    {
        return this.FateAutomation.TryHandleFateSelectIconStringPrompt(playerPosition);
    }

    internal bool TryHandleFateTalkPrompt(Vector3 playerPosition)
    {
        return this.FateAutomation.TryHandleFateTalkPrompt(playerPosition);
    }

    private bool TryInteractWithNearbyFateTarget(Vector3 playerPosition, Dalamud.Game.ClientState.Fates.IFate liveFate, bool preferNpcInteraction)
    {
        return this.FateAutomation.TryInteractWithNearbyFateTarget(playerPosition, liveFate, preferNpcInteraction);
    }

    private bool TrySetInteractionTarget(IGameObject target)
    {
        return this.FateAutomation.TrySetInteractionTarget(target);
    }

    private void ClearTrackedFateInteractionTarget(IntPtr trackedAddress)
    {
        this.FateAutomation.ClearTrackedFateInteractionTarget(trackedAddress);
    }

    internal bool TryOpenObjectInteraction(IGameObject target, FateInteractionState interaction)
    {
        return this.FateAutomation.TryOpenObjectInteraction(target, interaction);
    }
}
