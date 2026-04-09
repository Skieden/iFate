using System;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Dalamud.Game;
using Dalamud.Memory;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GatherBuddy.Automation;
using InteropGenerator.Runtime;
using Lumina.Excel.Sheets;

namespace GatherBuddy.AutoGather.Collectables;

public class CollectableWindowHandler
{
	public unsafe bool IsReady
	{
		get
		{
			if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("CollectablesShop", out AtkUnitBase* addon))
			{
				return GenericHelpers.IsAddonReady(addon);
			}
			return false;
		}
	}

	public unsafe void SelectJob(uint id)
	{
		//IL_002c: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_003b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0060: Unknown result type (might be due to invalid IL or missing references)
		if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("CollectablesShop", out AtkUnitBase* addon) && GenericHelpers.IsAddonReady(addon))
		{
			AtkValue* num = stackalloc AtkValue[2];
			AtkValue val = default(AtkValue);
			((AtkValue)(ref val))._002Ector();
			val.Type = (ValueType)3;
			val.Int = 14;
			Unsafe.Write(num, val);
			AtkValue* num2 = num + 1;
			((AtkValue)(ref val))._002Ector();
			val.Type = (ValueType)5;
			val.UInt = id;
			Unsafe.Write(num2, val);
			AtkValue* ptr = (AtkValue*)num;
			((AtkUnitBase)addon).FireCallback(2u, ptr, false);
		}
	}

	public unsafe void SelectItem(string itemName)
	{
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00dd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ea: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ec: Unknown result type (might be due to invalid IL or missing references)
		if (!GenericHelpers.TryGetAddonByName<AtkUnitBase>("CollectablesShop", out AtkUnitBase* addon) || !GenericHelpers.IsAddonReady(addon))
		{
			return;
		}
		int itemIndexOf = new TurninWindow(addon).GetItemIndexOf(itemName);
		bool isEnabled;
		Logger log;
		if (itemIndexOf == -1)
		{
			log = GatherBuddy.Log;
			Logger logger = log;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(71, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[CollectableWindowHandler] Item '");
				builder.AppendFormatted(itemName);
				builder.AppendLiteral("' not found in current collectable tab");
			}
			logger.Error(builder);
			return;
		}
		log = GatherBuddy.Log;
		Logger logger2 = log;
		Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(65, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder2.AppendLiteral("[CollectableWindowHandler] Firing SelectItem callback with index ");
			builder2.AppendFormatted(itemIndexOf);
		}
		logger2.Debug(builder2);
		AtkValue* num = stackalloc AtkValue[2];
		AtkValue val = default(AtkValue);
		((AtkValue)(ref val))._002Ector();
		val.Type = (ValueType)3;
		val.Int = 12;
		Unsafe.Write(num, val);
		AtkValue* num2 = num + 1;
		((AtkValue)(ref val))._002Ector();
		val.Type = (ValueType)5;
		val.UInt = (uint)itemIndexOf;
		Unsafe.Write(num2, val);
		AtkValue* ptr = (AtkValue*)num;
		((AtkUnitBase)addon).FireCallback(2u, ptr, false);
	}

	public void SelectItemById(uint itemId)
	{
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		Item row = Dalamud.GameData.GetExcelSheet<Item>((ClientLanguage?)null, (string)null).GetRow(itemId);
		string text = ((object)((Item)(ref row)).Name/*cast due to .constrained prefix*/).ToString();
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(49, 2, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("[CollectableWindowHandler] SelectItemById(");
			builder.AppendFormatted(itemId);
			builder.AppendLiteral(") -> '");
			builder.AppendFormatted(text);
			builder.AppendLiteral("'");
		}
		log.Debug(builder);
		SelectItem(text);
	}

	public unsafe void SubmitItem()
	{
		//IL_002c: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_003b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0060: Unknown result type (might be due to invalid IL or missing references)
		if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("CollectablesShop", out AtkUnitBase* addon) && GenericHelpers.IsAddonReady(addon))
		{
			AtkValue* num = stackalloc AtkValue[2];
			AtkValue val = default(AtkValue);
			((AtkValue)(ref val))._002Ector();
			val.Type = (ValueType)3;
			val.Int = 15;
			Unsafe.Write(num, val);
			AtkValue* num2 = num + 1;
			((AtkValue)(ref val))._002Ector();
			val.Type = (ValueType)5;
			val.UInt = 0u;
			Unsafe.Write(num2, val);
			AtkValue* ptr = (AtkValue*)num;
			((AtkUnitBase)addon).FireCallback(2u, ptr, true);
		}
	}

	public unsafe void CloseWindow()
	{
		if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("CollectablesShop", out AtkUnitBase* addon) && GenericHelpers.IsAddonReady(addon))
		{
			((AtkUnitBase)addon).Close(true);
		}
	}

	public unsafe int GetPurpleScripCount()
	{
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_004a: Invalid comparison between Unknown and I4
		try
		{
			if (!GenericHelpers.TryGetAddonByName<AtkUnitBase>("CollectablesShop", out AtkUnitBase* addon) || !GenericHelpers.IsAddonReady(addon))
			{
				return -1;
			}
			for (int i = 0; i < ((AtkUldManager)(&((AtkUnitBase)addon).UldManager)).NodeListCount; i++)
			{
				AtkResNode* ptr = ((AtkUldManager)(&((AtkUnitBase)addon).UldManager)).NodeList[i];
				if (ptr != null && (int)((AtkResNode)ptr).Type == 1 && ((AtkResNode)ptr).NodeId == 14)
				{
					AtkResNode* ptr2 = ((AtkResNode)ptr).ChildNode;
					if (ptr2 == null)
					{
						return -1;
					}
					if (((AtkResNode)ptr2).NodeId != 16)
					{
						ptr2 = ((AtkResNode)ptr2).NextSiblingNode;
					}
					if (ptr2 == null)
					{
						return -1;
					}
					AtkComponentNode* asAtkComponentNode = ((AtkResNode)ptr2).GetAsAtkComponentNode();
					if (asAtkComponentNode == null || ((AtkComponentNode)asAtkComponentNode).Component == null)
					{
						return -1;
					}
					AtkTextNode* asAtkTextNode = ((AtkTextNode)((AtkComponentBase)((AtkComponentNode)asAtkComponentNode).Component).GetTextNodeById(4u)).GetAsAtkTextNode();
					if (asAtkTextNode == null)
					{
						return -1;
					}
					string textValue = MemoryHelper.ReadSeStringNullTerminated((IntPtr)(nint)((CStringPointer)(&((Utf8String)(&((AtkTextNode)asAtkTextNode).NodeText)).StringPtr)).Value).TextValue;
					object obj;
					if (textValue == null)
					{
						obj = null;
					}
					else
					{
						string[] array = textValue.Split('/');
						obj = ((array != null) ? array[0] : null);
					}
					string text = (string)obj;
					if (string.IsNullOrEmpty(text))
					{
						return -1;
					}
					text = Regex.Replace(text, "[^\\d]", "");
					if (text.Length == 0)
					{
						return -1;
					}
					if (int.TryParse(text, out var result))
					{
						return result;
					}
					return -1;
				}
			}
			return -1;
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(61, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[CollectableWindowHandler] Error getting purple scrip count: ");
				builder.AppendFormatted(t);
			}
			log.Error(builder);
			return -1;
		}
	}
}
