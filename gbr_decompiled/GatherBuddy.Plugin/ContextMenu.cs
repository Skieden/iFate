using System;
using System.Collections.Generic;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Game.Inventory;
using Dalamud.Game.NativeWrapper;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using GatherBuddy.AutoGather.Helpers;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.Classes;
using GatherBuddy.Interfaces;

namespace GatherBuddy.Plugin;

public class ContextMenu : IDisposable
{
	private readonly IContextMenu _contextMenu;

	private readonly Executor _executor;

	private IGatherable? _lastGatherable;

	private GatherBuddy _plugin;

	private readonly MenuItem _menuItem;

	private readonly MenuItem _menuItemAuto;

	public ContextMenu(GatherBuddy plugin, IContextMenu menu, Executor executor)
	{
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0065: Unknown result type (might be due to invalid IL or missing references)
		//IL_0072: Expected O, but got Unknown
		//IL_0073: Unknown result type (might be due to invalid IL or missing references)
		//IL_0078: Unknown result type (might be due to invalid IL or missing references)
		//IL_007f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0086: Unknown result type (might be due to invalid IL or missing references)
		//IL_0093: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c9: Expected O, but got Unknown
		_plugin = plugin;
		_contextMenu = menu;
		_executor = executor;
		_menuItem = new MenuItem
		{
			IsEnabled = true,
			IsReturn = false,
			PrefixChar = 'G',
			Name = SeString.op_Implicit("Gather Manually"),
			OnClicked = OnClick,
			IsSubmenu = false,
			PrefixColor = 42
		};
		_menuItemAuto = new MenuItem
		{
			IsEnabled = true,
			IsReturn = false,
			PrefixChar = 'G',
			Name = SeString.op_Implicit("Add to Auto-Gather List"),
			OnClicked = OnClickAuto,
			IsSubmenu = false,
			PrefixColor = 42
		};
		if (GatherBuddy.Config.AddIngameContextMenus)
		{
			Enable();
		}
	}

	private void OnClick(IMenuItemClickedArgs args)
	{
		if (_lastGatherable != null)
		{
			_executor.GatherItem(_lastGatherable);
		}
	}

	private void OnClickAuto(IMenuItemClickedArgs args)
	{
		if (_lastGatherable is Gatherable item)
		{
			AutoGatherList autoGatherList = _plugin.Interface.CurrentAutoGatherList;
			if (autoGatherList == null)
			{
				autoGatherList = new AutoGatherList();
				_plugin.AutoGatherListsManager.AddList(autoGatherList);
			}
			_plugin.AutoGatherListsManager.AddItem(autoGatherList, item);
		}
	}

	public void Enable()
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Expected O, but got Unknown
		_contextMenu.OnMenuOpened += new OnMenuOpenedDelegate(OnContextMenuOpened);
	}

	public void Disable()
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Expected O, but got Unknown
		_contextMenu.OnMenuOpened -= new OnMenuOpenedDelegate(OnContextMenuOpened);
	}

	public void Dispose()
	{
		Disable();
	}

	private unsafe void OnContextMenuOpened(IMenuOpenedArgs args)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Invalid comparison between Unknown and I4
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0015: Expected O, but got Unknown
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		if ((int)((IMenuArgs)args).MenuType == 1)
		{
			MenuTargetInventory val = (MenuTargetInventory)((IMenuArgs)args).Target;
			object lastGatherable;
			if (!val.TargetItem.HasValue)
			{
				lastGatherable = null;
			}
			else
			{
				GameInventoryItem value = val.TargetItem.Value;
				lastGatherable = HandleItem(((GameInventoryItem)(ref value)).ItemId);
			}
			_lastGatherable = (IGatherable?)lastGatherable;
			goto IL_0217;
		}
		string addonName = ((IMenuArgs)args).AddonName;
		IGatherable lastGatherable2;
		if (addonName != null)
		{
			if (addonName == null)
			{
				goto IL_020e;
			}
			int length = addonName.Length;
			if (length <= 10)
			{
				if (length != 7)
				{
					if (length != 10)
					{
						goto IL_020e;
					}
					char c = addonName[6];
					if (c != 'N')
					{
						if (c != 'T')
						{
							if (c != 'a' || !(addonName == "ItemSearch"))
							{
								goto IL_020e;
							}
							lastGatherable2 = HandleItem((uint)((AgentContext)AgentContext.Instance()).UpdateCheckerParam);
						}
						else
						{
							if (!(addonName == "RecipeTree"))
							{
								goto IL_020e;
							}
							lastGatherable2 = CheckGameObjectItem(AgentById((AgentId)267), 40);
						}
					}
					else
					{
						if (!(addonName == "RecipeNote"))
						{
							goto IL_020e;
						}
						lastGatherable2 = CheckGameObjectItem("RecipeNote", 920);
					}
				}
				else
				{
					if (!(addonName == "ChatLog"))
					{
						goto IL_020e;
					}
					lastGatherable2 = CheckGameObjectItem("ChatLog", 2392, ValidateChatLogContext);
				}
			}
			else if (length != 13)
			{
				if (length != 18)
				{
					goto IL_020e;
				}
				char c = addonName[0];
				if (c != 'C')
				{
					if (c != 'R' || !(addonName == "RecipeMaterialList"))
					{
						goto IL_020e;
					}
					lastGatherable2 = CheckGameObjectItem(AgentById((AgentId)267), 40);
				}
				else
				{
					if (!(addonName == "ContentsInfoDetail"))
					{
						goto IL_020e;
					}
					lastGatherable2 = CheckGameObjectItem("ContentsInfo", 6092);
				}
			}
			else
			{
				if (!(addonName == "GatheringNote"))
				{
					goto IL_020e;
				}
				lastGatherable2 = CheckGatheringNote(args);
			}
		}
		else
		{
			lastGatherable2 = HandleSatisfactionSupply();
		}
		goto IL_0210;
		IL_0210:
		_lastGatherable = lastGatherable2;
		goto IL_0217;
		IL_0217:
		if (_lastGatherable != null)
		{
			args.AddMenuItem(_menuItem);
		}
		if (_lastGatherable is Gatherable)
		{
			args.AddMenuItem(_menuItemAuto);
		}
		return;
		IL_020e:
		lastGatherable2 = null;
		goto IL_0210;
	}

	private unsafe static IGatherable? CheckGatheringNote(IMenuOpenedArgs args)
	{
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		AgentInterfacePtr val = Dalamud.GameGui.FindAgentInterface("GatheringNote");
		if (val == AgentInterfacePtr.op_Implicit((IntPtr)IntPtr.Zero))
		{
			return null;
		}
		if (*(byte*)((nint)((IMenuArgs)args).AgentPtr + 56) != 4)
		{
			return null;
		}
		return HandleItem(*(uint*)((ulong)(nint)AgentInterfacePtr.op_Implicit(val) + 160uL));
	}

	private static IGatherable? HandleItem(uint itemId)
	{
		if (itemId >= 1000000)
		{
			itemId -= 1000000;
		}
		else if (itemId >= 500000)
		{
			itemId -= 500000;
		}
		if (Diadem.ApprovedToRawItemIds.TryGetValue(itemId, out var value))
		{
			itemId = value;
		}
		if (GatherBuddy.GameData.Gatherables.TryGetValue(itemId, out Gatherable value2))
		{
			return value2;
		}
		return GatherBuddy.GameData.Fishes.GetValueOrDefault(itemId);
	}

	private unsafe IGatherable? CheckGameObjectItem(nint agent, int offset, Func<nint, bool> validate)
	{
		if (agent == IntPtr.Zero || !validate(agent))
		{
			return null;
		}
		return HandleItem(*(uint*)(agent + offset));
	}

	private unsafe IGatherable? CheckGameObjectItem(nint agent, int offset)
	{
		if (agent == IntPtr.Zero)
		{
			return null;
		}
		return HandleItem(*(uint*)(agent + offset));
	}

	private IGatherable? CheckGameObjectItem(string name, int offset, Func<nint, bool> validate)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		return CheckGameObjectItem(AgentInterfacePtr.op_Implicit(Dalamud.GameGui.FindAgentInterface(name)), offset, validate);
	}

	private IGatherable? CheckGameObjectItem(string name, int offset)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		return CheckGameObjectItem(AgentInterfacePtr.op_Implicit(Dalamud.GameGui.FindAgentInterface(name)), offset);
	}

	private unsafe IGatherable? HandleSatisfactionSupply()
	{
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0054: Unknown result type (might be due to invalid IL or missing references)
		AgentInterfacePtr val = Dalamud.GameGui.FindAgentInterface("SatisfactionSupply");
		if (val == AgentInterfacePtr.op_Implicit((IntPtr)IntPtr.Zero))
		{
			return null;
		}
		return *(byte*)((ulong)(nint)AgentInterfacePtr.op_Implicit(val) + 84uL) switch
		{
			1 => HandleItem(*(uint*)((ulong)(nint)AgentInterfacePtr.op_Implicit(val) + 188uL)), 
			2 => HandleItem(*(uint*)((ulong)(nint)AgentInterfacePtr.op_Implicit(val) + 248uL)), 
			_ => null, 
		};
	}

	private unsafe static bool ValidateChatLogContext(nint agent)
	{
		return *(uint*)(agent + 2392 + 8) == 3;
	}

	private unsafe static nint AgentById(AgentId id)
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		UIModule* address = (UIModule*)Dalamud.GameGui.GetUIModule().Address;
		return (nint)((AgentModule)((UIModule)address).GetAgentModule()).GetAgentByInternalId(id);
	}
}
