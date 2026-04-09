using System.Globalization;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using GatherBuddy.Classes;
using GatherBuddy.Time;
using Lumina.Excel.Sheets;

namespace GatherBuddy.Plugin;

internal static class SeStringBuilderExtension
{
	public static SeStringBuilder AddColoredText(this SeStringBuilder builder, string text, int colorId)
	{
		return builder.AddUiForeground((ushort)colorId).AddText(text).AddUiForegroundOff();
	}

	public static SeStringBuilder AddFullMapLink(this SeStringBuilder builder, string name, Territory territory, float xCoord, float yCoord, bool openMapLink = false, bool withCoordinates = true, float fudgeFactor = 0.05f)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Expected O, but got Unknown
		uint id = territory.Id;
		TerritoryType data = territory.Data;
		MapLinkPayload val = new MapLinkPayload(id, ((TerritoryType)(ref data)).Map.RowId, xCoord, yCoord, fudgeFactor);
		if (openMapLink)
		{
			Dalamud.GameGui.OpenMapWithMapLink(val);
		}
		if (withCoordinates)
		{
			name = $"{name} ({xCoord.ToString("00.0", CultureInfo.InvariantCulture)}, {yCoord.ToString("00.0", CultureInfo.InvariantCulture)})";
		}
		return builder.AddUiForeground((ushort)549).AddUiGlow((ushort)550).Add((Payload)(object)val)
			.AddUiForeground((ushort)500)
			.AddUiGlow((ushort)501)
			.AddText($"{57531}")
			.AddUiGlowOff()
			.AddUiForegroundOff()
			.AddText(name)
			.Add((Payload)(object)RawPayload.LinkTerminator)
			.AddUiGlowOff()
			.AddUiForegroundOff();
	}

	public static SeStringBuilder AddFullItemLink(this SeStringBuilder builder, uint itemId, string itemName)
	{
		return builder.AddItemLink(itemId, false, itemName);
	}

	public static SeStringBuilder DelayString(this SeStringBuilder builder, TimeInterval uptime)
	{
		if (uptime.Start > GatherBuddy.Time.ServerTime)
		{
			return builder.AddText("will be up in ").AddColoredText(TimeInterval.DurationString(uptime.Start, GatherBuddy.Time.ServerTime, shortString: false), GatherBuddy.Config.SeColorArguments);
		}
		return builder.AddText("will be up for the next ").AddColoredText(TimeInterval.DurationString(uptime.End, GatherBuddy.Time.ServerTime, shortString: false), GatherBuddy.Config.SeColorArguments);
	}
}
