using System;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.System.Memory;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace iFate.Services;

internal static unsafe class ClientInterop
{
    public static bool TryExecuteGameCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command) || !command.StartsWith('/'))
        {
            return false;
        }

        var uiModule = UIModule.Instance();
        if (uiModule == null)
        {
            return false;
        }

        Utf8String* payload = null;
        try
        {
            payload = Utf8String.FromString(command);
            uiModule->ProcessChatBoxEntry(payload, IntPtr.Zero, false);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (payload != null)
            {
                payload->Dtor();
                IMemorySpace.Free<Utf8String>(payload);
            }
        }
    }

    public static int GetCurrentTerritoryIntendedUseId()
    {
        var gameMain = GameMain.Instance();
        if (gameMain is null) return -1;
        return (int)gameMain->CurrentTerritoryIntendedUseId;
    }

    public static bool IsPlayerStateAvailable()
    {
        return FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState.Instance() is not null;
    }

    public static bool IsAetherCurrentZoneComplete(uint aetherFlgRowId)
    {
        var playerState = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState.Instance();
        if (playerState is null) return false;
        return playerState->IsAetherCurrentZoneComplete(aetherFlgRowId);
    }

    public static bool IsActionReady(ActionType actionType, uint actionId, ulong target = 3758096384uL)
    {
        var am = ActionManager.Instance();
        if (am is null) return false;
        try
        {
            return am->GetActionStatus(actionType, actionId, target, true, true, null) == 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool UseAction(ActionType actionType, uint actionId, ulong target = 3758096384uL)
    {
        var am = ActionManager.Instance();
        if (am is null) return false;
        try
        {
            return am->UseAction(actionType, actionId, target, 0, 0, 0, null);
        }
        catch
        {
            return false;
        }
    }

    public static bool IsMountUnlocked(uint mountId)
    {
        var playerState = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState.Instance();
        if (playerState is null) return false;
        return playerState->IsMountUnlocked(mountId);
    }

    public static uint GetGil()
    {
        unsafe
        {
            var inv = FFXIVClientStructs.FFXIV.Client.Game.InventoryManager.Instance();
            if (inv is null) return 0;
            try { return (uint)inv->GetGil(); } catch { return 0; }
        }
    }

    public static int GetInventoryItemCount(uint itemId)
    {
        unsafe
        {
            var inv = FFXIVClientStructs.FFXIV.Client.Game.InventoryManager.Instance();
            if (inv is null) return 0;
            try { return inv->GetInventoryItemCount(itemId, false, true, true, 0); } catch { return 0; }
        }
    }

    public static uint GetCurrentClassJobExp()
    {
        unsafe
        {
            var playerState = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState.Instance();
            if (playerState is null) return 0;
            try { return playerState->GetCurrentClassJobExp(); } catch { return 0; }
        }
    }

    public static uint GetCurrentClassJobNeededExp()
    {
        unsafe
        {
            var playerState = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState.Instance();
            if (playerState is null) return 0;
            try { return playerState->GetCurrentClassJobNeededExp(); } catch { return 0; }
        }
    }

    public static uint GetGameObjectFateId(IntPtr gameObjectAddress)
    {
        if (gameObjectAddress == IntPtr.Zero) return 0;
        unsafe
        {
            try
            {
                var raw = (FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)gameObjectAddress;
                return raw->FateId;
            }
            catch
            {
                return 0;
            }
        }
    }

    public static bool TryGetCharacterCastTargetLocation(IntPtr characterAddress, out System.Numerics.Vector3 targetLocation)
    {
        targetLocation = default;
        if (characterAddress == IntPtr.Zero) return false;

        unsafe
        {
            try
            {
                var castInfo = ((FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)characterAddress)->GetCastInfo();
                if (castInfo is null) return false;
                targetLocation = new System.Numerics.Vector3(castInfo->TargetLocation.X, castInfo->TargetLocation.Y, castInfo->TargetLocation.Z);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
