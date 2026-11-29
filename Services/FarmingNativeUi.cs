using FFXIVClientStructs.FFXIV.Component.GUI;

namespace iFate.Services;

internal static unsafe class FarmingNativeUi
{
    public static bool Click(AtkUnitBase* addon, AtkComponentButton* button)
    {
        if (addon == null || !addon->IsVisible || button == null || !button->IsEnabled || button->OwnerNode == null) return false;
        var current = button->OwnerNode->AtkResNode.AtkEventManager.Event;
        if (current == null) return false;
        // Match the registered component-button event, as AddonMaster does.
        // Event 9 is MouseClick; component buttons can register ButtonClick (25).
        addon->ReceiveEvent(current->State.EventType, (int)current->Param, current, null);
        return true;
    }

    public static void SendInts(AtkUnitBase* addon, bool update, params int[] arguments)
    {
        if (addon == null || arguments.Length is < 1 or > 12) return;
        var values = stackalloc AtkValue[arguments.Length];
        for (var i = 0; i < arguments.Length; i++) { values[i] = default; values[i].Type = AtkValueType.Int; values[i].Int = arguments[i]; }
        addon->FireCallback((uint)arguments.Length, values, update);
    }
}
