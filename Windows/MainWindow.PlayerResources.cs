using Dalamud.Game.Inventory;
using FFXIVClientStructs.FFXIV.Client.Game;
using GamePlayerState = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const uint BicolorGemstoneItemId = 26807;

    private PlayerResourceSnapshot GetPlayerResourceSnapshot()
    {
        uint gil = 0;
        uint currentExp = 0;
        uint neededExp = 0;

        unsafe
        {
            var inventoryManager = InventoryManager.Instance();
            if (inventoryManager is not null)
            {
                gil = inventoryManager->GetGil();
            }

            var playerState = GamePlayerState.Instance();
            if (playerState is not null)
            {
                currentExp = playerState->GetCurrentClassJobExp();
                neededExp = playerState->GetCurrentClassJobNeededExp();
            }
        }

        return new PlayerResourceSnapshot(
            this.GetBicolorGemstoneCount(),
            gil,
            Math.Max(0, (int)this.playerState.Level),
            currentExp,
            neededExp);
    }

    private uint GetBicolorGemstoneCount()
    {
        unsafe
        {
            var inventoryManager = InventoryManager.Instance();
            if (inventoryManager is not null)
            {
                var directCount = inventoryManager->GetInventoryItemCount(BicolorGemstoneItemId, false, true, true, 0);
                if (directCount > 0)
                {
                    return (uint)directCount;
                }
            }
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

    private readonly record struct PlayerResourceSnapshot(
        uint BicolorGemstones,
        uint Gil,
        int Level,
        uint CurrentExp,
        uint NeededExp);
}