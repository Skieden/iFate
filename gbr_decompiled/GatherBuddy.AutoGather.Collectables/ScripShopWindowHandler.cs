using System.Linq;
using System.Runtime.CompilerServices;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GatherBuddy.AutoGather.Collectables.Data;
using GatherBuddy.Automation;

namespace GatherBuddy.AutoGather.Collectables;

public class ScripShopWindowHandler
{
	private int _currentPage = -1;

	private int _currentSubPage = -1;

	public unsafe bool IsReady
	{
		get
		{
			if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("InclusionShop", out AtkUnitBase* addon))
			{
				return GenericHelpers.IsAddonReady(addon);
			}
			return false;
		}
	}

	public unsafe void OpenShop()
	{
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		if (GenericHelpers.TryGetAddonByName("SelectIconString", out var addon))
		{
			AtkValue* intPtr = stackalloc AtkValue[1];
			AtkValue val = default(AtkValue);
			((AtkValue)(ref val))._002Ector();
			val.Type = (ValueType)3;
			val.Int = 0;
			Unsafe.Write(intPtr, val);
			AtkValue* ptr = (AtkValue*)intPtr;
			((AtkUnitBase)addon).FireCallback(1u, ptr, false);
		}
	}

	public unsafe void SelectPage(int page)
	{
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0054: Unknown result type (might be due to invalid IL or missing references)
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		//IL_0062: Unknown result type (might be due to invalid IL or missing references)
		//IL_0086: Unknown result type (might be due to invalid IL or missing references)
		//IL_0090: Invalid comparison between Unknown and I4
		_currentPage = page;
		if (!GenericHelpers.TryGetAddonByName("InclusionShop", out var addon))
		{
			return;
		}
		AtkValue* num = stackalloc AtkValue[2];
		AtkValue val = default(AtkValue);
		((AtkValue)(ref val))._002Ector();
		val.Type = (ValueType)3;
		val.Int = 12;
		Unsafe.Write(num, val);
		AtkValue* num2 = num + 1;
		((AtkValue)(ref val))._002Ector();
		val.Type = (ValueType)5;
		val.UInt = (uint)page;
		Unsafe.Write(num2, val);
		AtkValue* ptr = (AtkValue*)num;
		for (int i = 0; i < ((AtkUldManager)(&((AtkUnitBase)addon).UldManager)).NodeListCount; i++)
		{
			AtkResNode* ptr2 = ((AtkUldManager)(&((AtkUnitBase)addon).UldManager)).NodeList[i];
			if ((int)((AtkResNode)ptr2).Type == 1015 && ((AtkResNode)ptr2).NodeId == 7)
			{
				AtkComponentNode* asAtkComponentNode = ((AtkResNode)ptr2).GetAsAtkComponentNode();
				if (asAtkComponentNode != null && ((AtkComponentNode)asAtkComponentNode).Component != null)
				{
					((AtkComponentDropDownList)((AtkComponentNode)asAtkComponentNode).GetAsAtkComponentDropdownList()).SelectItem(page);
					((AtkUnitBase)addon).FireCallback(2u, ptr, false);
				}
			}
		}
	}

	public unsafe void SelectSubPage(int subPage)
	{
		//IL_002b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0039: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		_currentSubPage = subPage;
		if (GenericHelpers.TryGetAddonByName("InclusionShop", out var addon))
		{
			AtkValue* num = stackalloc AtkValue[2];
			AtkValue val = default(AtkValue);
			((AtkValue)(ref val))._002Ector();
			val.Type = (ValueType)3;
			val.Int = 13;
			Unsafe.Write(num, val);
			AtkValue* num2 = num + 1;
			((AtkValue)(ref val))._002Ector();
			val.Type = (ValueType)5;
			val.UInt = (uint)subPage;
			Unsafe.Write(num2, val);
			AtkValue* ptr = (AtkValue*)num;
			((AtkUnitBase)addon).FireCallback(2u, ptr, false);
		}
	}

	public unsafe bool SelectItem(uint itemId, int amount)
	{
		//IL_0172: Unknown result type (might be due to invalid IL or missing references)
		//IL_0180: Unknown result type (might be due to invalid IL or missing references)
		//IL_0182: Unknown result type (might be due to invalid IL or missing references)
		//IL_0199: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ab: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c7: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d6: Unknown result type (might be due to invalid IL or missing references)
		if (!GenericHelpers.TryGetAddonByName("InclusionShop", out var addon))
		{
			return false;
		}
		ScripShopItem scripShopItem = ScripShopItemManager.ShopItems.FirstOrDefault((ScripShopItem x) => x.ItemId == itemId);
		bool isEnabled;
		Logger log;
		if (scripShopItem == null || scripShopItem.Page != _currentPage || scripShopItem.SubPage != _currentSubPage)
		{
			log = GatherBuddy.Log;
			Logger logger = log;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(69, 3, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[ScripShopWindowHandler] Item ID ");
				builder.AppendFormatted(itemId);
				builder.AppendLiteral(" not found in current page=");
				builder.AppendFormatted(_currentPage);
				builder.AppendLiteral(" subpage=");
				builder.AppendFormatted(_currentSubPage);
			}
			logger.Error(builder);
			return false;
		}
		log = GatherBuddy.Log;
		Logger logger2 = log;
		Logger.InformationInterpolatedStringHandler builder2 = new Logger.InformationInterpolatedStringHandler(78, 5, log, out isEnabled);
		if (isEnabled)
		{
			builder2.AppendLiteral("[ScripShopWindowHandler] SelectItem: itemId=");
			builder2.AppendFormatted(itemId);
			builder2.AppendLiteral(", index=");
			builder2.AppendFormatted(scripShopItem.Index);
			builder2.AppendLiteral(", amount=");
			builder2.AppendFormatted(amount);
			builder2.AppendLiteral(", page=");
			builder2.AppendFormatted(_currentPage);
			builder2.AppendLiteral(", subpage=");
			builder2.AppendFormatted(_currentSubPage);
		}
		logger2.Information(builder2);
		AtkValue* num = stackalloc AtkValue[3];
		AtkValue val = default(AtkValue);
		((AtkValue)(ref val))._002Ector();
		val.Type = (ValueType)3;
		val.Int = 14;
		Unsafe.Write(num, val);
		AtkValue* num2 = num + 1;
		((AtkValue)(ref val))._002Ector();
		val.Type = (ValueType)5;
		val.UInt = (uint)scripShopItem.Index;
		Unsafe.Write(num2, val);
		AtkValue* num3 = num + 2;
		((AtkValue)(ref val))._002Ector();
		val.Type = (ValueType)5;
		val.UInt = (uint)amount;
		Unsafe.Write(num3, val);
		AtkValue* ptr = (AtkValue*)num;
		((AtkUnitBase)addon).FireCallback(3u, ptr, false);
		return true;
	}

	public unsafe void PurchaseItem()
	{
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		if (GenericHelpers.TryGetAddonByName("ShopExchangeItemDialog", out var addon))
		{
			AtkValue* intPtr = stackalloc AtkValue[1];
			AtkValue val = default(AtkValue);
			((AtkValue)(ref val))._002Ector();
			val.Type = (ValueType)3;
			val.Int = 0;
			Unsafe.Write(intPtr, val);
			AtkValue* ptr = (AtkValue*)intPtr;
			((AtkUnitBase)addon).FireCallback(1u, ptr, false);
			((AtkUnitBase)addon).Close(true);
		}
	}

	public unsafe int GetScripCount()
	{
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Invalid comparison between Unknown and I4
		if (!GenericHelpers.TryGetAddonByName("InclusionShop", out var addon))
		{
			return -1;
		}
		for (int i = 0; i < ((AtkUldManager)(&((AtkUnitBase)addon).UldManager)).NodeListCount; i++)
		{
			AtkResNode* ptr = ((AtkUldManager)(&((AtkUnitBase)addon).UldManager)).NodeList[i];
			if (ptr != null && (int)((AtkResNode)ptr).Type == 3 && ((AtkResNode)ptr).NodeId == 4)
			{
				AtkTextNode* asAtkTextNode = ((AtkResNode)ptr).GetAsAtkTextNode();
				if (asAtkTextNode != null && int.TryParse(((object)(*(Utf8String*)(&((AtkTextNode)asAtkTextNode).NodeText))/*cast due to .constrained prefix*/).ToString().Replace(",", "").Replace(".", "")
					.Replace(" ", ""), out var result))
				{
					return result;
				}
			}
		}
		return -1;
	}

	public unsafe void CloseShop()
	{
		if (GenericHelpers.TryGetAddonByName("InclusionShop", out var addon))
		{
			((AtkUnitBase)addon).Close(true);
		}
	}
}
