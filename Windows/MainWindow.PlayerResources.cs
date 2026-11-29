﻿using Dalamud.Game.Inventory;
using FFXIVClientStructs.FFXIV.Client.Game;
using iFate.Services;
using GamePlayerState = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const uint BicolorGemstoneItemId = 26807;

    private PlayerResourceSnapshot GetPlayerResourceSnapshot()
    {
        var gil = ClientInterop.GetGil();
        var currentExp = ClientInterop.GetCurrentClassJobExp();
        var neededExp = ClientInterop.GetCurrentClassJobNeededExp();

        return new PlayerResourceSnapshot(
            this.GetBicolorGemstoneCount(),
            gil,
            Math.Max(0, (int)this.playerState.Level),
            currentExp,
            neededExp);
    }

    private uint GetBicolorGemstoneCount()
    {
        var directCount = ClientInterop.GetInventoryItemCount(BicolorGemstoneItemId);
        if (directCount > 0)
        {
            return (uint)directCount;
        }

        uint total = 0;
        foreach (var item in this.gameInventory.GetInventoryItems(GameInventoryType.Currency))
        {
            if (item.ItemId != BicolorGemstoneItemId && item.BaseItemId != BicolorGemstoneItemId)
            {
                continue;
            }

            total += (uint)item.Quantity;
        }

        return total;
    }

    internal int GetCurrentPlayerLevel()
    {
        return Math.Max(0, (int)this.playerState.Level);
    }

    private readonly record struct PlayerResourceSnapshot(
        uint BicolorGemstones,
        uint Gil,
        int Level,
        uint CurrentExp,
        uint NeededExp);
}
