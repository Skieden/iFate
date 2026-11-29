using System.Numerics;
namespace iFate.Services;
public static class LcarsPalette
{
    public static readonly Vector4 Background = new(.018f, .022f, .035f, 1);
    public static readonly Vector4 Surface = new(.055f, .063f, .09f, 1);
    public static readonly Vector4 Text = new(.95f, .95f, 1f, 1);
    public static readonly Vector4 Ink = new(.025f, .025f, .045f, 1);
    public static readonly Vector4 Amber = new(1f, .69f, .36f, 1);
    public static readonly Vector4 Lavender = new(.75f, .65f, .94f, 1);
    public static readonly Vector4 Blue = new(.51f, .71f, .94f, 1);
    public static readonly Vector4 Coral = new(.97f, .52f, .47f, 1);
    public static readonly Vector4 Muted = new(.68f, .72f, .83f, 1);
    public static Vector4 Segment(int index) => Math.Abs(index % 4) switch { 0 => Amber, 1 => Lavender, 2 => Blue, _ => Coral };
}
