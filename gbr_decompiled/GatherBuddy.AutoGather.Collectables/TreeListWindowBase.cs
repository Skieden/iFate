using System;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Component.GUI;
using FFXIVClientStructs.Interop;
using FFXIVClientStructs.STD;

namespace GatherBuddy.AutoGather.Collectables;

public abstract class TreeListWindowBase
{
	protected unsafe readonly AtkUnitBase* Addon;

	protected unsafe readonly AtkComponentTreeList* TreeList;

	protected readonly StdVector<Pointer<AtkComponentTreeListItem>> Items;

	protected readonly string[] Labels;

	protected readonly int ItemCount;

	protected unsafe TreeListWindowBase(AtkUnitBase* addon)
	{
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		Addon = addon;
		TreeList = FindTreeList(addon);
		ItemCount = ((AtkComponentTreeList)TreeList).Items.Count;
		Items = ((AtkComponentTreeList)TreeList).Items;
		Labels = new string[ItemCount];
		PopulateLabels();
	}

	public int GetItemIndexOf(string label)
	{
		for (int i = 0; i < Labels.Length; i++)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(37, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[TreeListWindowBase] GetItemIndexOf(");
				builder.AppendFormatted(label);
				builder.AppendLiteral(")");
			}
			log.Debug(builder);
			if (Labels[i].Contains(label, StringComparison.OrdinalIgnoreCase))
			{
				return i;
			}
		}
		return -1;
	}

	protected unsafe abstract bool IsTargetNode(AtkResNode* node);

	protected unsafe abstract string ExtractLabel(AtkComponentTreeListItem* item);

	private unsafe AtkComponentTreeList* FindTreeList(AtkUnitBase* addon)
	{
		for (int i = 0; i < ((AtkUldManager)(&((AtkUnitBase)addon).UldManager)).NodeListCount; i++)
		{
			AtkResNode* ptr = ((AtkUldManager)(&((AtkUnitBase)addon).UldManager)).NodeList[i];
			if (IsTargetNode(ptr))
			{
				AtkComponentNode* asAtkComponentNode = ((AtkResNode)ptr).GetAsAtkComponentNode();
				if (asAtkComponentNode != null && ((AtkComponentNode)asAtkComponentNode).Component != null)
				{
					return (AtkComponentTreeList*)((AtkComponentNode)asAtkComponentNode).Component;
				}
			}
		}
		return null;
	}

	private unsafe void PopulateLabels()
	{
		for (int i = 0; i < ItemCount; i++)
		{
			AtkComponentTreeListItem* value = Items[i].Value;
			Labels[i] = ((value != null) ? ExtractLabel(value) : string.Empty);
		}
	}
}
