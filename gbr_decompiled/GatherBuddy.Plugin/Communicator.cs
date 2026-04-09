using System;
using System.Linq;
using Dalamud.Game;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using ElliLib.Log;
using GatherBuddy.Alarms;
using GatherBuddy.Enums;
using GatherBuddy.Interfaces;
using GatherBuddy.Structs;
using GatherBuddy.Time;

namespace GatherBuddy.Plugin;

public static class Communicator
{
	public delegate SeStringBuilder ReplacePlaceholder(SeStringBuilder builder, string placeholder);

	public static void Print(SeString message)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Expected O, but got Unknown
		XivChatEntry val = new XivChatEntry
		{
			Message = message,
			Name = SeString.Empty,
			Type = GatherBuddy.Config.ChatTypeMessage
		};
		Dalamud.Chat.Print(val);
	}

	public static void PrintError(SeString message)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Expected O, but got Unknown
		XivChatEntry val = new XivChatEntry
		{
			Message = message,
			Name = SeString.Empty,
			Type = GatherBuddy.Config.ChatTypeError
		};
		Dalamud.Chat.Print(val);
	}

	public static void Print(string message)
	{
		Print(SeString.op_Implicit(message));
	}

	public static void PrintError(string message)
	{
		PrintError(SeString.op_Implicit(message));
	}

	public static void Print(string left, string center, int color, string right)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		SeStringBuilder val = new SeStringBuilder();
		val.AddText(left).AddColoredText(center, color).AddText(right);
		Print(val.BuiltString);
	}

	public static void PrintError(string left, string center, int color, string right)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		SeStringBuilder val = new SeStringBuilder();
		val.AddText(left).AddColoredText(center, color).AddText(right);
		PrintError(val.BuiltString);
	}

	public static void PrintClipboardMessage(string objectType, string name, Exception? e = null)
	{
		if (e != null)
		{
			name = ((name.Length > 0) ? name : "<Unnamed>");
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(30, 3, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Could not save ");
				builder.AppendFormatted(objectType);
				builder.AppendFormatted(name);
				builder.AppendLiteral(" to Clipboard:\n");
				builder.AppendFormatted(e);
			}
			log.Error(builder);
			PrintError("Could not save " + objectType, name, GatherBuddy.Config.SeColorNames, " to Clipboard.");
		}
		else if (GatherBuddy.Config.PrintClipboardMessages)
		{
			Print(objectType, (name.Length > 0) ? name : "<Unnamed>", GatherBuddy.Config.SeColorNames, " saved to Clipboard.");
		}
	}

	public static void PrintUptime(TimeInterval uptime)
	{
		if (GatherBuddy.Config.PrintUptime && !uptime.Equals(TimeInterval.Always) && !uptime.Equals(TimeInterval.Invalid) && !uptime.Equals(TimeInterval.Never))
		{
			if (uptime.Start > GatherBuddy.Time.ServerTime)
			{
				Print("Next up in ", TimeInterval.DurationString(uptime.Start, GatherBuddy.Time.ServerTime, shortString: false), GatherBuddy.Config.SeColorArguments, ".");
			}
			else
			{
				Print("Currently up for the next ", TimeInterval.DurationString(uptime.End, GatherBuddy.Time.ServerTime, shortString: false), GatherBuddy.Config.SeColorArguments, ".");
			}
		}
	}

	public static void PrintCoordinates(SeString link)
	{
		if (GatherBuddy.Config.WriteCoordinates)
		{
			Print(link);
		}
	}

	private static SeString Format(string format, ReplacePlaceholder func)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Expected O, but got Unknown
		SeStringBuilder val = new SeStringBuilder();
		int num = 0;
		int num2 = -1;
		for (int i = 0; i < format.Length; i++)
		{
			if (format[i] == '{')
			{
				num2 = i;
			}
			else if (num2 != -1 && format[i] == '}')
			{
				val.AddText(format.Substring(num, num2 - num));
				string placeholder = format.Substring(num2, i - num2 + 1);
				func(val, placeholder);
				num = i + 1;
				num2 = -1;
			}
		}
		if (num != format.Length)
		{
			int num3 = num;
			val.AddText(format.Substring(num3, format.Length - num3));
		}
		return val.BuiltString;
	}

	public static void PrintIdentifiedItem(string name, IGatherable? item)
	{
		if (item == null)
		{
			Print("Could not find item corresponding to \"", name, GatherBuddy.Config.SeColorNames, "\".");
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.VerboseInterpolatedStringHandler builder = new Logger.VerboseInterpolatedStringHandler(40, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Could not find item corresponding to \"");
				builder.AppendFormatted(name);
				builder.AppendLiteral("\".");
			}
			log.Verbose(builder);
		}
		else
		{
			if (GatherBuddy.Config.IdentifiedGatherableFormat.Length > 0)
			{
				Print(FormatIdentifiedItemMessage(GatherBuddy.Config.IdentifiedGatherableFormat, name, item));
			}
			GatherBuddy.Log.Verbose("Identified {Item} for \"{Input}\".", item.ItemId, item.Name[(ClientLanguage)1], name);
		}
	}

	public static void PrintAlarmMessage(Alarm alarm, ILocation location, TimeInterval uptime)
	{
		if (GatherBuddy.Config.AlarmFormat.Length > 0)
		{
			Print(FormatAlarmMessage(GatherBuddy.Config.AlarmFormat, alarm, location, uptime));
		}
		GatherBuddy.Log.Verbose("{Alarm} {Item} {DelayString} at {Location}.", alarm.Name, alarm.Item.Name[(ClientLanguage)1], string.Empty, location.Name);
	}

	public static void LocationNotFound(IGatherable? item, GatheringType? type)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Expected O, but got Unknown
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		SeStringBuilder val = new SeStringBuilder();
		val.AddText("No associated location or attuned aetheryte found for ");
		if (item != null)
		{
			val.AddFullItemLink(item.ItemId, item.Name[GatherBuddy.Language]);
		}
		else
		{
			val.AddColoredText("Unknown", GatherBuddy.Config.SeColorNames);
		}
		if (type.HasValue)
		{
			val.AddText(" with condition ").AddColoredText(type.Value.ToString(), GatherBuddy.Config.SeColorArguments);
		}
		val.AddText(".");
		Print(val.BuiltString);
		GatherBuddy.Log.Verbose(val.BuiltString.TextValue);
	}

	public static void NoItemName(string command, string itemType)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		PrintError(new SeStringBuilder().AddText("Please supply a (partial) " + itemType + " name, ").AddColoredText("alarm", GatherBuddy.Config.SeColorArguments).AddText(" or ")
			.AddColoredText("next", GatherBuddy.Config.SeColorArguments)
			.AddText(" for ")
			.AddColoredText(command, GatherBuddy.Config.SeColorCommands)
			.AddText(".")
			.BuiltString);
		}

		public static void NoBaitFound(Bait bait)
		{
			//IL_0000: Unknown result type (might be due to invalid IL or missing references)
			PrintError(new SeStringBuilder().AddText("Bait ").AddFullItemLink(bait.Id, bait.Name).AddText(" could not be equipped because you do not carry it.")
				.BuiltString);
			}

			public static void NoGatherGroup(string groupName)
			{
				PrintError("The gather group ", groupName, GatherBuddy.Config.SeColorNames, " does not exist.");
			}

			public static void NoGatherGroupItem(string groupName, int minute)
			{
				//IL_0000: Unknown result type (might be due to invalid IL or missing references)
				//IL_0005: Unknown result type (might be due to invalid IL or missing references)
				SeStringBuilder val = new SeStringBuilder();
				val.AddText("The gather group ").AddColoredText(groupName, GatherBuddy.Config.SeColorNames).AddText(" has no item corresponding to the eorzea time ")
					.AddColoredText($"{minute / 60:D2}:{minute % 60:D2}", GatherBuddy.Config.SeColorArguments)
					.AddText(".");
				PrintError(val.BuiltString);
			}

			private static SeString FormatIdentifiedItemMessage(string format, string input, IGatherable item)
			{
				return Format(format, Replace);
				SeStringBuilder Replace(SeStringBuilder builder, string s)
				{
					//IL_003d: Unknown result type (might be due to invalid IL or missing references)
					string text = s.ToLowerInvariant();
					if (text == "{item}")
					{
						return builder.AddFullItemLink(item.ItemId, item.Name[GatherBuddy.Language]);
					}
					if (text == "{input}")
					{
						return builder.AddColoredText(input, GatherBuddy.Config.SeColorArguments);
					}
					return builder.AddText(s);
				}
			}

			private static SeString FormatAlarmMessage(string format, Alarm alarm, ILocation location, TimeInterval uptime)
			{
				//IL_003f: Unknown result type (might be due to invalid IL or missing references)
				//IL_0049: Expected O, but got Unknown
				SeString obj = Format(format, NodeReplace);
				obj.Payloads.Insert(0, (Payload)new UIForegroundPayload((ushort)GatherBuddy.Config.SeColorAlarm));
				obj.Payloads.Add((Payload)(object)UIForegroundPayload.UIForegroundOff);
				return obj;
				SeStringBuilder NodeReplace(SeStringBuilder builder, string s)
				{
					//IL_00c3: Unknown result type (might be due to invalid IL or missing references)
					return (SeStringBuilder)(s.ToLowerInvariant() switch
					{
						"{alarm}" => builder.AddColoredText(alarm.Name.Any() ? ("[" + alarm.Name + "]") : "[Alarm]", GatherBuddy.Config.SeColorNames), 
						"{item}" => builder.AddFullItemLink(alarm.Item.ItemId, alarm.Item.Name[GatherBuddy.Language]), 
						"{offset}" => builder.AddText(alarm.SecondOffset.ToString()), 
						"{delaystring}" => builder.DelayString(uptime), 
						"{location}" => builder.AddFullMapLink(location.Name, location.Territory, (float)location.IntegralXCoord / 100f, (float)location.IntegralYCoord / 100f), 
						_ => builder.AddText(s), 
					});
				}
			}
		}
