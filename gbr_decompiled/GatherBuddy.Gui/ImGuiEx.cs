using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Plugin;

namespace GatherBuddy.Gui;

public static class ImGuiEx
{
	public readonly record struct RequiredPluginInfo
	{
		public readonly string InternalName;

		public readonly string? VanityName;

		public readonly Version? MinVersion;

		public RequiredPluginInfo(string internalName)
		{
			InternalName = internalName;
			VanityName = null;
			MinVersion = null;
		}

		public RequiredPluginInfo(string internalName, string vanityName)
		{
			InternalName = internalName;
			VanityName = vanityName;
			MinVersion = null;
		}

		public RequiredPluginInfo(string internalName, Version minVersion)
		{
			InternalName = internalName;
			VanityName = null;
			MinVersion = minVersion;
		}

		public RequiredPluginInfo(string internalName, string vanityName, Version minVersion)
		{
			InternalName = internalName;
			VanityName = vanityName;
			MinVersion = minVersion;
		}
	}

	public static void PluginAvailabilityIndicator(IEnumerable<RequiredPluginInfo> pluginInfos, string? prependText = null, bool all = true)
	{
		//IL_006a: Unknown result type (might be due to invalid IL or missing references)
		//IL_009a: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c9: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e2: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_030a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0328: Unknown result type (might be due to invalid IL or missing references)
		//IL_0222: Unknown result type (might be due to invalid IL or missing references)
		//IL_0242: Unknown result type (might be due to invalid IL or missing references)
		//IL_0247: Unknown result type (might be due to invalid IL or missing references)
		//IL_0267: Unknown result type (might be due to invalid IL or missing references)
		//IL_0282: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c9: Unknown result type (might be due to invalid IL or missing references)
		if (prependText == null)
		{
			prependText = (all ? "The following plugins are required to be installed and enabled:" : "One of the following plugins is required to be installed and enabled");
		}
		bool flag = ((!all) ? pluginInfos.Any((RequiredPluginInfo requiredPluginInfo) => Dalamud.PluginInterface.InstalledPlugins.Any((IExposedPlugin x) => x.IsLoaded && x.InternalName == requiredPluginInfo.InternalName && (requiredPluginInfo.MinVersion == null || x.Version >= requiredPluginInfo.MinVersion))) : pluginInfos.All((RequiredPluginInfo requiredPluginInfo) => Dalamud.PluginInterface.InstalledPlugins.Any((IExposedPlugin x) => x.IsLoaded && x.InternalName == requiredPluginInfo.InternalName && (requiredPluginInfo.MinVersion == null || x.Version >= requiredPluginInfo.MinVersion))));
		ImGui.SameLine();
		ImGui.PushFont(UiBuilder.IconFont);
		Vector4 vector = (flag ? ImGuiColors.ParsedGreen : ImGuiColors.DalamudRed);
		ImGui.TextColored(ref vector, ImU8String.op_Implicit(flag ? FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61452) : "\uf00d"));
		ImGui.PopFont();
		if (!ImGui.IsItemHovered())
		{
			return;
		}
		ImGui.BeginTooltip();
		ImGui.PushTextWrapPos(ImGui.GetFontSize() * 35f);
		ImGui.TextUnformatted(ImU8String.op_Implicit(prependText));
		ImGui.PopTextWrapPos();
		foreach (RequiredPluginInfo info in pluginInfos)
		{
			IExposedPlugin val = Dalamud.PluginInterface.InstalledPlugins.FirstOrDefault((Func<IExposedPlugin, bool>)((IExposedPlugin x) => x.IsLoaded && x.InternalName == info.InternalName));
			if (val != null)
			{
				if (info.MinVersion == null || val.Version >= info.MinVersion)
				{
					vector = ImGuiColors.ParsedGreen;
					ImGui.TextColored(ref vector, ImU8String.op_Implicit("- " + (info.VanityName ?? info.InternalName) + ((info.MinVersion == null) ? "" : $" {info.MinVersion}+")));
					continue;
				}
				vector = ImGuiColors.ParsedGreen;
				ImU8String val2 = new ImU8String(3, 1);
				((ImU8String)(ref val2)).AppendLiteral("- ");
				((ImU8String)(ref val2)).AppendFormatted<string>(info.VanityName ?? info.InternalName);
				((ImU8String)(ref val2)).AppendLiteral(" ");
				ImGui.TextColored(ref vector, val2);
				ImGui.SameLine(0f, 0f);
				vector = ImGuiColors.DalamudRed;
				ImU8String val3 = new ImU8String(2, 1);
				((ImU8String)(ref val3)).AppendFormatted<Version>(info.MinVersion);
				((ImU8String)(ref val3)).AppendLiteral("+ ");
				ImGui.TextColored(ref vector, val3);
				ImGui.SameLine(0f, 0f);
				ImGui.TextUnformatted(ImU8String.op_Implicit("(outdated)"));
			}
			else
			{
				vector = ImGuiColors.DalamudRed;
				ImGui.TextColored(ref vector, ImU8String.op_Implicit("- " + (info.VanityName ?? info.InternalName) + " " + ((info.MinVersion == null) ? "" : $"{info.MinVersion}+ ")));
				ImGui.SameLine(0f, 0f);
				ImGui.TextUnformatted(ImU8String.op_Implicit("(not installed)"));
			}
		}
		ImGui.EndTooltip();
	}

	public static void InfoMarker(string helpText, Vector4? color = null, string? symbolOverride = null, bool sameLine = true, bool preserveCursor = false)
	{
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_008d: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c3: Unknown result type (might be due to invalid IL or missing references)
		if (preserveCursor && sameLine)
		{
			ImGui.SameLine(0f, 0f);
		}
		else if (sameLine)
		{
			ImGui.SameLine();
		}
		Vector2 cursorPos = ImGui.GetCursorPos();
		ImGui.PushFont(UiBuilder.IconFont);
		if (preserveCursor)
		{
			ImGui.SetCursorPosX(ImGui.GetCursorPosX() - ImGui.CalcTextSize(ImU8String.op_Implicit(symbolOverride ?? FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61530)), false, -1f).X);
		}
		Vector4 vector = color ?? ImGuiColors.DalamudGrey3;
		ImGui.TextColored(ref vector, ImU8String.op_Implicit(symbolOverride ?? FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61530)));
		ImGui.PopFont();
		if (preserveCursor)
		{
			ImGui.SetCursorPos(cursorPos);
		}
		if (ImGui.IsItemHovered())
		{
			ImGui.BeginTooltip();
			ImGui.PushTextWrapPos(ImGui.GetFontSize() * 35f);
			ImGui.TextUnformatted(ImU8String.op_Implicit(helpText));
			ImGui.PopTextWrapPos();
			ImGui.EndTooltip();
		}
	}

	public static bool HoveredAndClicked(string? tooltip = null, ImGuiMouseButton btn = (ImGuiMouseButton)0, bool requireCtrl = false)
	{
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_0040: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		if (ImGui.IsItemHovered() && ImGui.GetMouseDragDelta().X < 2f && ImGui.GetMouseDragDelta().Y < 2f)
		{
			if (tooltip != null)
			{
				ImGui.SetTooltip(ImU8String.op_Implicit(tooltip));
			}
			ImGui.SetMouseCursor((ImGuiMouseCursor)7);
			if (requireCtrl)
			{
				ImGuiIOPtr iO = ImGui.GetIO();
				if (!((ImGuiIOPtr)(ref iO)).KeyCtrl)
				{
					return false;
				}
			}
			return ImGui.IsMouseReleased(btn);
		}
		return false;
	}
}
