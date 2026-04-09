using System;
using Dalamud.Game.Text.SeStringHandling;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace GatherBuddy.AutoGather.Collectables;

public class TurninWindow : TreeListWindowBase
{
	public unsafe TurninWindow(AtkUnitBase* addon)
		: base(addon)
	{
	}

	protected unsafe override bool IsTargetNode(AtkResNode* node)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Invalid comparison between Unknown and I4
		if ((int)((AtkResNode)node).Type == 1028)
		{
			return ((AtkResNode)node).NodeId == 28;
		}
		return false;
	}

	protected unsafe override string ExtractLabel(AtkComponentTreeListItem* item)
	{
		return SeString.Parse(((AtkComponentTreeListItem)item).StringValues[0].Value).TextValue;
	}

	public new unsafe int GetItemIndexOf(string label)
	{
		//IL_00a5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0131: Unknown result type (might be due to invalid IL or missing references)
		//IL_0134: Invalid comparison between Unknown and I4
		//IL_00fb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0136: Unknown result type (might be due to invalid IL or missing references)
		//IL_0139: Invalid comparison between Unknown and I4
		Logger log = GatherBuddy.Log;
		Logger logger = log;
		bool isEnabled;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(56, 2, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("[TurninWindow] GetItemIndexOf searching for '");
			builder.AppendFormatted(label);
			builder.AppendLiteral("' in ");
			builder.AppendFormatted(Labels.Length);
			builder.AppendLiteral(" items");
		}
		logger.Debug(builder);
		int num = 0;
		for (int i = 0; i < Labels.Length; i++)
		{
			AtkComponentTreeListItem* value = Items[i].Value;
			if (value == null)
			{
				continue;
			}
			uint num2 = ((((AtkComponentTreeListItem)value).UIntValues.Count > 0) ? ((AtkComponentTreeListItem)value).UIntValues[0] : 0u);
			AtkComponentTreeListItemType val = (AtkComponentTreeListItemType)(num2 & 0xF);
			log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(56, 4, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[TurninWindow] Index ");
				builder2.AppendFormatted(i);
				builder2.AppendLiteral(": RawType=0x");
				builder2.AppendFormatted(num2, "X");
				builder2.AppendLiteral(", MaskedType=");
				builder2.AppendFormatted<AtkComponentTreeListItemType>(val);
				builder2.AppendLiteral(", Label='");
				builder2.AppendFormatted(Labels[i]);
				builder2.AppendLiteral("'");
			}
			logger2.Debug(builder2);
			if ((int)val == 2 || (int)val == 4)
			{
				GatherBuddy.Log.Debug("[TurninWindow] Skipping group header");
				continue;
			}
			if (Labels[i].Contains(label, StringComparison.OrdinalIgnoreCase))
			{
				log = GatherBuddy.Log;
				Logger logger3 = log;
				Logger.DebugInterpolatedStringHandler builder3 = new Logger.DebugInterpolatedStringHandler(59, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder3.AppendLiteral("[TurninWindow] Found match at item index ");
					builder3.AppendFormatted(num);
					builder3.AppendLiteral(" (absolute index ");
					builder3.AppendFormatted(i);
					builder3.AppendLiteral(")");
				}
				logger3.Debug(builder3);
				return num;
			}
			num++;
		}
		log = GatherBuddy.Log;
		Logger logger4 = log;
		Logger.DebugInterpolatedStringHandler builder4 = new Logger.DebugInterpolatedStringHandler(36, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder4.AppendLiteral("[TurninWindow] No match found for '");
			builder4.AppendFormatted(label);
			builder4.AppendLiteral("'");
		}
		logger4.Debug(builder4);
		return -1;
	}
}
