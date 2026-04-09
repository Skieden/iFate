using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Memory;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GatherBuddy.AutoGather.Collectables;
using GatherBuddy.AutoGather.Collectables.Data;

namespace GatherBuddy.Automation;

public static class AddonMaster
{
	public class SelectYesno : AddonMasterBase<AddonSelectYesno>
	{
		public unsafe string TextLegacy
		{
			get
			{
				if (((AddonSelectYesno)base.Addon).PromptText == null)
				{
					return string.Empty;
				}
				return Regex.Replace(MemoryHelper.ReadSeString(&((AtkTextNode)((AddonSelectYesno)base.Addon).PromptText).NodeText).TextValue, "\\s+", " ").Trim();
			}
		}

		public SelectYesno(nint addon)
			: base(addon)
		{
		}

		public unsafe SelectYesno(void* addon)
			: base(addon)
		{
		}

		public unsafe void Yes()
		{
			if (((AddonSelectYesno)base.Addon).YesButton != null)
			{
				if (!((AtkComponentButton)((AddonSelectYesno)base.Addon).YesButton).IsEnabled)
				{
					GatherBuddy.Log.Debug("[AddonMaster.SelectYesno] Force enabling Yes button");
					ushort* ptr = (ushort*)(&((AtkResNode)(&((AtkComponentNode)((AtkComponentBase)(&((AtkComponentButton)((AddonSelectYesno)base.Addon).YesButton).AtkComponentBase)).OwnerNode).AtkResNode)).NodeFlags);
					*ptr ^= 0x20;
				}
				Callback.Fire(base.Base, true, 0);
			}
		}

		public unsafe void No()
		{
			ClickButtonIfEnabled(((AddonSelectYesno)base.Addon).NoButton);
		}
	}

	public class SelectString : AddonMasterBase<AddonSelectString>
	{
		public struct Entry
		{
			private readonly SelectString _parent;

			public int Index { get; init; }

			public Entry(SelectString parent, int index)
			{
				_parent = parent;
				Index = index;
			}

			public unsafe void Select()
			{
				Callback.Fire(_parent.Base, true, Index);
			}
		}

		public unsafe int EntryCount => ((PopupMenu)(&((PopupMenuDerive)(&((AddonSelectString)base.Addon).PopupMenu)).PopupMenu)).EntryCount;

		public Entry[] Entries
		{
			get
			{
				Entry[] array = new Entry[EntryCount];
				for (int i = 0; i < array.Length; i++)
				{
					array[i] = new Entry(this, i);
				}
				return array;
			}
		}

		public SelectString(nint addon)
			: base(addon)
		{
		}

		public unsafe SelectString(void* addon)
			: base(addon)
		{
		}
	}

	public class Talk : AddonMasterBase<AddonTalk>
	{
		public Talk(nint addon)
			: base(addon)
		{
		}

		public unsafe Talk(void* addon)
			: base(addon)
		{
		}

		public unsafe void Click()
		{
			//IL_0012: Unknown result type (might be due to invalid IL or missing references)
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			AtkEvent* ptr = stackalloc AtkEvent[1] { CreateAtkEvent(132) };
			AtkEventData* ptr2 = (AtkEventData*)stackalloc AtkEventData[1];
			for (int i = 0; i < Unsafe.SizeOf<AtkEventData>(); i++)
			{
				((sbyte*)ptr2)[i] = 0;
			}
			((AtkUnitBase)base.Base).ReceiveEvent((AtkEventType)3, 0, ptr, ptr2);
			((AtkUnitBase)base.Base).ReceiveEvent((AtkEventType)9, 0, ptr, ptr2);
			((AtkUnitBase)base.Base).ReceiveEvent((AtkEventType)4, 0, ptr, ptr2);
		}
	}

	public class Repair : AddonMasterBase<AddonRepair>
	{
		public Repair(nint addon)
			: base(addon)
		{
		}

		public unsafe Repair(void* addon)
			: base(addon)
		{
		}

		public unsafe void RepairAll()
		{
			AtkComponentButton* repairAllButton = ((AddonRepair)base.Addon).RepairAllButton;
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(51, 3, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[Repair] RepairAllButton: null=");
				builder.AppendFormatted(repairAllButton == null);
				builder.AppendLiteral(", enabled=");
				builder.AppendFormatted(repairAllButton != null && ((AtkComponentButton)repairAllButton).IsEnabled);
				builder.AppendLiteral(", visible=");
				builder.AppendFormatted(repairAllButton != null && ((AtkResNode)(&((AtkComponentNode)((AtkComponentBase)(&((AtkComponentButton)repairAllButton).AtkComponentBase)).OwnerNode).AtkResNode)).IsVisible());
			}
			log.Debug(builder);
			if (repairAllButton != null && base.Base != null && ((AtkUnitBase)base.Base).IsReady)
			{
				Callback.Fire(base.Base, true, 0);
				GatherBuddy.Log.Debug("[Repair] Fired callback(0) on Repair addon");
			}
		}
	}

	public class ContentsFinderConfirm : AddonMasterBase<AddonContentsFinderConfirm>
	{
		public ContentsFinderConfirm(nint addon)
			: base(addon)
		{
		}

		public unsafe ContentsFinderConfirm(void* addon)
			: base(addon)
		{
		}

		public unsafe void Commence()
		{
			if (((AddonContentsFinderConfirm)base.Addon).CommenceButton != null && ((AtkComponentButton)((AddonContentsFinderConfirm)base.Addon).CommenceButton).IsEnabled && ((AtkResNode)(&((AtkComponentNode)((AtkComponentBase)(&((AtkComponentButton)((AddonContentsFinderConfirm)base.Addon).CommenceButton).AtkComponentBase)).OwnerNode).AtkResNode)).IsVisible())
			{
				Callback.Fire(base.Base, true, 8);
			}
		}

		public unsafe void Withdraw()
		{
			ClickButtonIfEnabled(((AddonContentsFinderConfirm)base.Addon).WithdrawButton);
		}

		public unsafe void Wait()
		{
			ClickButtonIfEnabled(((AddonContentsFinderConfirm)base.Addon).WaitButton);
		}
	}

	public class PurifyResult : AddonMasterBase<AtkUnitBase>
	{
		public unsafe SeString BannerSeString => MemoryHelper.ReadSeString(&((AtkTextNode)((AtkUnitBase)base.Base).GetTextNodeById(2u)).NodeText);

		public string BannerText => ((object)BannerSeString).ToString();

		public unsafe AtkComponentButton* AutomaticButton => ((AtkUnitBase)base.Addon).GetComponentButtonById(19u);

		public unsafe AtkComponentButton* CloseButton => ((AtkUnitBase)base.Addon).GetComponentButtonById(20u);

		public PurifyResult(nint addon)
			: base(addon)
		{
		}

		public unsafe PurifyResult(void* addon)
			: base(addon)
		{
		}

		public unsafe void Automatic()
		{
			ClickButtonIfEnabled(AutomaticButton);
		}

		public unsafe void Close()
		{
			ClickButtonIfEnabled(CloseButton);
		}
	}

	public class MaterializeDialog : AddonMasterBase<AtkUnitBase>
	{
		public MaterializeDialog(nint addon)
			: base(addon)
		{
		}

		public unsafe MaterializeDialog(void* addon)
			: base(addon)
		{
		}

		public unsafe MaterializeDialog(AtkUnitBase* addon)
			: base((nint)addon)
		{
		}

		public unsafe void Materialize()
		{
			if (base.Base != null && ((AtkUnitBase)base.Base).IsReady)
			{
				Callback.Fire(base.Base, true, 0);
			}
		}
	}

	public class InclusionShop : AddonMasterBase<AtkUnitBase>
	{
		public struct ShopItem
		{
			public uint ItemId;

			public int Index;
		}

		public unsafe ShopItem[] ShopItems
		{
			get
			{
				if (base.Base == null || !((AtkUnitBase)base.Base).IsReady)
				{
					return Array.Empty<ShopItem>();
				}
				List<ShopItem> list = new List<ShopItem>();
				foreach (ScripShopItem shopItem in ScripShopItemManager.ShopItems)
				{
					list.Add(new ShopItem
					{
						ItemId = shopItem.ItemId,
						Index = shopItem.Index
					});
				}
				return list.ToArray();
			}
		}

		public InclusionShop(nint addon)
			: base(addon)
		{
		}

		public unsafe InclusionShop(void* addon)
			: base(addon)
		{
		}

		public unsafe InclusionShop(AtkUnitBase* addon)
			: base((nint)addon)
		{
		}
	}
}
