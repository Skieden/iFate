using System.Reflection;

namespace iFate.Services;

public static class ExternalFarmingState
{
    public static bool OwnsFarming(object? controller)
    {
        if (controller is null) return false;
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var type = controller.GetType();
        return type.GetProperty("Running", flags)?.GetValue(controller) is true
            && type.GetProperty("Paused", flags)?.GetValue(controller) is not true;
    }
}
