namespace iFate.Services;

public static class ResponsiveLayout
{
    public static int Columns(float width, float minimum, int maximum, float spacing = 10)
    {
        if (!float.IsFinite(width) || width <= 0 || !float.IsFinite(minimum) || minimum <= 0) return 1;
        return Math.Clamp((int)((width + spacing) / (minimum + spacing)), 1, Math.Max(1, maximum));
    }
    public static bool UseSidebar(float width, float fontSize) => width >= 900 * Math.Max(1, fontSize / 13);
    public static bool SplitOverview(float width, float fontSize) => width >= 640 * Math.Max(1, fontSize / 13);
    public static float BodyHeight(float available, float dock) => Math.Max(1, available - Math.Max(0, dock) - 8);
}
