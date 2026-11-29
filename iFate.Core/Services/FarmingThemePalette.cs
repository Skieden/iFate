using System.Numerics;
namespace iFate.Services;
public static class FarmingThemePalette
{
    public static Vector4 Accent(string? theme,bool light) => (theme,light) switch
    {
        ("Azure",true) => new(.12f,.35f,.64f,1),
        ("Azure",false) => new(.28f,.60f,.96f,1),
        ("Emerald",true) => new(.10f,.40f,.26f,1),
        ("Emerald",false) => new(.25f,.78f,.48f,1),
        ("Crimson",true) => new(.66f,.12f,.20f,1),
        ("Crimson",false) => new(.96f,.32f,.42f,1),
        (_,true) => new(.42f,.26f,.74f,1),
        _ => new(.62f,.42f,.96f,1)
    };
}
