﻿using System;
using iFate.Windows;

namespace iFate.Services;

internal sealed class FateInteractionContext
{
    private FateInteractionState? activeInteraction;

    public FateInteractionState? ActiveInteraction => this.activeInteraction;

    public event Action<FateInteractionState>? OnInteractionArmed;
    public event Action<FateInteractionState>? OnInteractionCleared;

    public void Arm(FateInteractionState interaction)
    {
        this.activeInteraction = interaction;
        this.OnInteractionArmed?.Invoke(interaction);
    }

    public void Clear()
    {
        if (this.activeInteraction is { } interaction)
        {
            this.activeInteraction = null;
            this.OnInteractionCleared?.Invoke(interaction);
        }
    }
}
