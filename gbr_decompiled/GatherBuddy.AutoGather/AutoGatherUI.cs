using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using ElliLib;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using GatherBuddy.CustomInfo;
using GatherBuddy.Helpers;
using GatherBuddy.Plugin;
using Lumina.Excel.Sheets;
using Newtonsoft.Json;

namespace GatherBuddy.AutoGather;

public static class AutoGatherUI
{
	public static void DrawAutoGatherStatus()
	{
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_004f: Unknown result type (might be due to invalid IL or missing references)
		bool enabled = GatherBuddy.AutoGather.Enabled;
		if (ImGui.Checkbox(ImU8String.op_Implicit("Enabled"), ref enabled))
		{
			GatherBuddy.AutoGather.Enabled = enabled;
		}
		ImU8String val = default(ImU8String);
		((ImU8String)(ref val))._002Ector(8, 1);
		((ImU8String)(ref val)).AppendLiteral("Status: ");
		((ImU8String)(ref val)).AppendFormatted<string>(GatherBuddy.AutoGather.AutoStatus);
		ImGui.Text(val);
	}

	public static void DrawDebugTables()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d8: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Expected O, but got Unknown
		//IL_0148: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f4: Expected O, but got Unknown
		//IL_0177: Unknown result type (might be due to invalid IL or missing references)
		//IL_018d: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a3: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_01cf: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e5: Unknown result type (might be due to invalid IL or missing references)
		//IL_01fb: Unknown result type (might be due to invalid IL or missing references)
		//IL_012a: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_02d2: Unknown result type (might be due to invalid IL or missing references)
		//IL_02f3: Unknown result type (might be due to invalid IL or missing references)
		//IL_031a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0347: Unknown result type (might be due to invalid IL or missing references)
		//IL_0378: Unknown result type (might be due to invalid IL or missing references)
		//IL_043d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0442: Unknown result type (might be due to invalid IL or missing references)
		//IL_045e: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ae: Unknown result type (might be due to invalid IL or missing references)
		//IL_04b3: Unknown result type (might be due to invalid IL or missing references)
		//IL_04cf: Unknown result type (might be due to invalid IL or missing references)
		//IL_03c9: Unknown result type (might be due to invalid IL or missing references)
		//IL_03ce: Unknown result type (might be due to invalid IL or missing references)
		//IL_03ea: Unknown result type (might be due to invalid IL or missing references)
		//IL_0621: Unknown result type (might be due to invalid IL or missing references)
		//IL_0626: Unknown result type (might be due to invalid IL or missing references)
		//IL_0642: Unknown result type (might be due to invalid IL or missing references)
		//IL_0544: Unknown result type (might be due to invalid IL or missing references)
		//IL_0549: Unknown result type (might be due to invalid IL or missing references)
		//IL_0565: Unknown result type (might be due to invalid IL or missing references)
		//IL_0679: Unknown result type (might be due to invalid IL or missing references)
		//IL_059b: Unknown result type (might be due to invalid IL or missing references)
		//IL_05a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_05ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_05c9: Unknown result type (might be due to invalid IL or missing references)
		if (ImGui.Button(ImU8String.op_Implicit("Import Node Offsets from Clipboard"), default(Vector2)))
		{
			JsonSerializerSettings val = new JsonSerializerSettings();
			foreach (OffsetPair item in JsonConvert.DeserializeObject<List<OffsetPair>>(ImGuiUtil.GetClipboardText(), val) ?? new List<OffsetPair>())
			{
				WorldData.NodeOffsets[item.Original] = item.Offset;
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(27, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Added offset ");
					builder.AppendFormatted(item);
					builder.AppendLiteral(" to dictionary");
				}
				log.Information(builder);
			}
			WorldData.SaveOffsetsToFile();
			GatherBuddy.Log.Information("Import complete");
		}
		ImGui.SameLine();
		if (ImGui.Button(ImU8String.op_Implicit("Export Node Offsets to Clipboard"), default(Vector2)))
		{
			JsonSerializerSettings val2 = new JsonSerializerSettings();
			ImGui.SetClipboardText(ImU8String.op_Implicit(JsonConvert.SerializeObject((object)WorldData.NodeOffsets.Select((KeyValuePair<Vector3, Vector3> x) => new OffsetPair(x.Key, x.Value)).ToList(), (Formatting)1, val2)));
			GatherBuddy.Log.Information("Node offsets exported to clipboard");
		}
		if (!ImGui.BeginTable(ImU8String.op_Implicit("##nearbyNodesTable"), 7, (ImGuiTableFlags)1985, default(Vector2), 0f))
		{
			return;
		}
		ImGui.TableSetupColumn(ImU8String.op_Implicit("Name"), (ImGuiTableColumnFlags)0, 0f, 0u);
		ImGui.TableSetupColumn(ImU8String.op_Implicit("Targetable"), (ImGuiTableColumnFlags)0, 0f, 0u);
		ImGui.TableSetupColumn(ImU8String.op_Implicit("NodeId"), (ImGuiTableColumnFlags)0, 0f, 0u);
		ImGui.TableSetupColumn(ImU8String.op_Implicit("Position"), (ImGuiTableColumnFlags)0, 0f, 0u);
		ImGui.TableSetupColumn(ImU8String.op_Implicit("Distance"), (ImGuiTableColumnFlags)0, 0f, 0u);
		ImGui.TableSetupColumn(ImU8String.op_Implicit("Auto Offsets"), (ImGuiTableColumnFlags)0, 0f, 0u);
		ImGui.TableSetupColumn(ImU8String.op_Implicit("Action"), (ImGuiTableColumnFlags)0, 0f, 0u);
		ImGui.TableHeadersRow();
		IPlayerCharacter? obj = Player.Object;
		Vector3 playerPosition = ((obj != null) ? ((IGameObject)obj).Position : Vector3.Zero);
		foreach (IGameObject item2 in from o in (IEnumerable<IGameObject>)Dalamud.Objects
			where (int)o.ObjectKind == 6
			orderby Vector3.Distance(o.Position, playerPosition)
			select o)
		{
			ImGui.TableNextRow();
			ImGui.TableSetColumnIndex(0);
			ImGui.Text(ImU8String.op_Implicit(((object)item2.Name).ToString()));
			ImGui.TableSetColumnIndex(1);
			ImGui.Text(ImU8String.op_Implicit(item2.IsTargetable ? "Y" : "N"));
			ImGui.TableSetColumnIndex(2);
			ImGui.Text(ImU8String.op_Implicit(item2.BaseId.ToString()));
			ImGui.TableSetColumnIndex(3);
			ImGui.Text(ImU8String.op_Implicit(item2.Position.ToString()));
			ImGui.TableSetColumnIndex(4);
			ImGui.Text(ImU8String.op_Implicit(Vector3.Distance(playerPosition, item2.Position).ToString()));
			ImGui.TableSetColumnIndex(5);
			ImGui.Text(ImU8String.op_Implicit(AutoOffsets.GetOffsetCount(item2.BaseId, item2.Position).ToString()));
			ImGui.TableSetColumnIndex(6);
			ushort territoryType = Dalamud.ClientState.TerritoryType;
			if (GatherBuddy.Config.AutoGatherConfig.BlacklistedNodesByTerritoryId.TryGetValue(territoryType, out List<Vector3> value) && value.Contains(item2.Position) && value != null)
			{
				ImU8String val3 = new ImU8String(13, 1);
				((ImU8String)(ref val3)).AppendLiteral("Unblacklist##");
				((ImU8String)(ref val3)).AppendFormatted<Vector3>(item2.Position);
				if (ImGui.Button(val3, default(Vector2)))
				{
					value.Remove(item2.Position);
					if (value.Count == 0)
					{
						GatherBuddy.Config.AutoGatherConfig.BlacklistedNodesByTerritoryId.Remove(territoryType);
					}
					GatherBuddy.Config.Save();
				}
			}
			else
			{
				ImU8String val4 = new ImU8String(11, 1);
				((ImU8String)(ref val4)).AppendLiteral("Blacklist##");
				((ImU8String)(ref val4)).AppendFormatted<Vector3>(item2.Position);
				if (ImGui.Button(val4, default(Vector2)))
				{
					if (value == null)
					{
						value = new List<Vector3>();
						GatherBuddy.Config.AutoGatherConfig.BlacklistedNodesByTerritoryId[territoryType] = value;
					}
					value.Add(item2.Position);
					GatherBuddy.Config.Save();
				}
			}
			ImU8String val5 = new ImU8String(10, 1);
			((ImU8String)(ref val5)).AppendLiteral("Navigate##");
			((ImU8String)(ref val5)).AppendFormatted<Vector3>(item2.Position);
			if (ImGui.Button(val5, default(Vector2)))
			{
				if (GatherBuddy.AutoGather.Enabled)
				{
					Communicator.PrintError("[GatherBuddyReborn] Auto-Gather is enabled! Unable to navigate.");
					return;
				}
				VNavmesh.Path.Stop();
				VNavmesh.SimpleMove.PathfindAndMoveTo(item2.Position, GatherBuddy.AutoGather.ShouldFly(item2.Position));
			}
			if (WorldData.NodeOffsets.TryGetValue(item2.Position, out var value2))
			{
				ImU8String val6 = new ImU8String(15, 1);
				((ImU8String)(ref val6)).AppendLiteral("Remove Offset##");
				((ImU8String)(ref val6)).AppendFormatted<Vector3>(item2.Position);
				if (ImGui.Button(val6, default(Vector2)))
				{
					WorldData.NodeOffsets.Remove(item2.Position);
					WorldData.SaveOffsetsToFile();
				}
				ImGui.Text(ImU8String.op_Implicit(value2.ToString()));
				ImU8String val7 = new ImU8String(20, 1);
				((ImU8String)(ref val7)).AppendLiteral("Navigate to Offset##");
				((ImU8String)(ref val7)).AppendFormatted<Vector3>(item2.Position);
				if (ImGui.Button(val7, default(Vector2)))
				{
					if (GatherBuddy.AutoGather.Enabled)
					{
						Communicator.PrintError("[GatherBuddyReborn] Auto-Gather is enabled! Unable to navigate.");
						return;
					}
					VNavmesh.Path.Stop();
					VNavmesh.SimpleMove.PathfindAndMoveTo(value2, GatherBuddy.AutoGather.ShouldFly(value2));
				}
			}
			else
			{
				ImU8String val8 = new ImU8String(12, 1);
				((ImU8String)(ref val8)).AppendLiteral("Add Offset##");
				((ImU8String)(ref val8)).AppendFormatted<Vector3>(item2.Position);
				if (ImGui.Button(val8, default(Vector2)))
				{
					WorldData.AddOffset(item2.Position, playerPosition);
				}
				ImGui.Text(ImU8String.op_Implicit(playerPosition.ToString()));
			}
		}
		ImGui.EndTable();
	}

	public unsafe static void DrawMountSelector()
	{
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_0078: Unknown result type (might be due to invalid IL or missing references)
		//IL_007e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0093: Unknown result type (might be due to invalid IL or missing references)
		//IL_011c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0121: Unknown result type (might be due to invalid IL or missing references)
		//IL_0134: Unknown result type (might be due to invalid IL or missing references)
		//IL_0139: Unknown result type (might be due to invalid IL or missing references)
		//IL_014d: Unknown result type (might be due to invalid IL or missing references)
		ImGui.PushItemWidth(200f);
		PlayerState* ptr = PlayerState.Instance();
		Mount val = ((IEnumerable<Mount>)Dalamud.GameData.GetExcelSheet<Mount>((ClientLanguage?)null, (string)null)).First((Mount x) => ((Mount)(ref x)).RowId == GatherBuddy.Config.AutoGatherConfig.AutoGatherMountId);
		string text = ((object)((Mount)(ref val)).Singular/*cast due to .constrained prefix*/).ToString().ToProperCase();
		if (string.IsNullOrEmpty(text))
		{
			text = "Mount Roulette";
		}
		if (!ImGui.BeginCombo(ImU8String.op_Implicit("Select Mount"), ImU8String.op_Implicit(text), (ImGuiComboFlags)0))
		{
			return;
		}
		if (ImGui.Selectable(ImU8String.op_Implicit("Mount Roulette"), GatherBuddy.Config.AutoGatherConfig.AutoGatherMountId == 0, (ImGuiSelectableFlags)0, default(Vector2)))
		{
			GatherBuddy.Config.AutoGatherConfig.AutoGatherMountId = 0u;
			GatherBuddy.Config.Save();
		}
		foreach (Mount item in ((IEnumerable<Mount>)Dalamud.GameData.GetExcelSheet<Mount>((ClientLanguage?)null, (string)null)).OrderBy((Mount x) => ((object)((Mount)(ref x)).Singular/*cast due to .constrained prefix*/).ToString().ToProperCase()))
		{
			Mount current = item;
			if (((PlayerState)ptr).IsMountUnlocked(((Mount)(ref current)).RowId) && ImGui.Selectable(ImU8String.op_Implicit(((object)((Mount)(ref current)).Singular/*cast due to .constrained prefix*/).ToString().ToProperCase()), GatherBuddy.Config.AutoGatherConfig.AutoGatherMountId == ((Mount)(ref current)).RowId, (ImGuiSelectableFlags)0, default(Vector2)))
			{
				GatherBuddy.Config.AutoGatherConfig.AutoGatherMountId = ((Mount)(ref current)).RowId;
				GatherBuddy.Config.Save();
			}
		}
		ImGui.EndCombo();
	}

	public static string ToProperCase(this string input)
	{
		return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(input.ToLower());
	}
}
