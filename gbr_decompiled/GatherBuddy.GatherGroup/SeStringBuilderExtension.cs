using Dalamud.Game.Text.SeStringHandling;
using GatherBuddy.Config;

namespace GatherBuddy.GatherGroup;

internal static class SeStringBuilderExtension
{
	public static SeStringBuilder ColoredText(this SeStringBuilder builder, string text, int colorIdx)
	{
		if (!Configuration.ForegroundColors.ContainsKey(colorIdx))
		{
			return builder.AddText(text);
		}
		return builder.AddUiForeground((ushort)colorIdx).AddText(text).AddUiForegroundOff();
	}
}
