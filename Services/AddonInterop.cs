using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace iFate.Services;

internal static unsafe class AddonInterop
{
    private static readonly Regex WhitespaceRegex = new("\\s+", RegexOptions.Compiled);
    public static bool IsAddonVisibleAndReady(IntPtr addonAddress)
        => addonAddress != IntPtr.Zero && ((AtkUnitBase*)addonAddress)->IsVisible && IsAddonFullyLoadedAndReady(addonAddress);

    public static bool IsAddonFullyLoadedAndReady(IntPtr addonAddress)
    {
        if (addonAddress == IntPtr.Zero) return false;
        var unit = (AtkUnitBase*)addonAddress;
        return unit->IsFullyLoaded() && unit->IsReady;
    }

    public static string? ReadYesNoPrompt(IntPtr addonAddress)
    {
        if (addonAddress == IntPtr.Zero) return null;
        var addon = (AddonSelectYesno*)addonAddress;
        try
        {
            if (addon->PromptText is not null)
            {
                var raw = addon->PromptText->NodeText.ExtractText();
                if (!string.IsNullOrWhiteSpace(raw))
                    return WhitespaceRegex.Replace(raw, " ").Trim();
            }
        }
        catch
        {
            // PromptText pointer may be stale if addon is mid-teardown
        }

        return ReadAddonString(addonAddress, 0);
    }

    public static string? ReadAddonString(IntPtr addonAddress, int index)
    {
        if (addonAddress == IntPtr.Zero) return null;
        var addon = (AtkUnitBase*)addonAddress;
        if (addon is null || addon->AtkValues is null || index < 0 || index >= addon->AtkValuesCount)
            return null;

        try
        {
            var raw = addon->AtkValues[index].GetValueAsString();
            if (string.IsNullOrWhiteSpace(raw)) return null;
            return WhitespaceRegex.Replace(raw, " ").Trim();
        }
        catch { return null; }
    }

    public static List<string> ReadSelectStringChoices(IntPtr addonAddress)
    {
        List<string> choices = [];
        if (addonAddress == IntPtr.Zero) return choices;
        var addon = (AtkUnitBase*)addonAddress;
        if (addon is null || addon->AtkValues is null) return choices;

        for (var i = 7; i < addon->AtkValuesCount; i++)
        {
            try
            {
                var text = addon->AtkValues[i].GetValueAsString();
                if (!string.IsNullOrWhiteSpace(text)) choices.Add(WhitespaceRegex.Replace(text, " ").Trim());
            }
            catch { }
        }

        return choices;
    }

    public static List<string> ReadSelectIconStringChoices(IntPtr addonAddress)
    {
        List<string> choices = [];
        if (addonAddress == IntPtr.Zero) return choices;
        var addon = (AtkUnitBase*)addonAddress;
        if (addon is null || addon->AtkValues is null || addon->AtkValuesCount <= 5) return choices;

        for (var i = 5; i < addon->AtkValuesCount; i++)
        {
            try
            {
                var text = addon->AtkValues[i].GetValueAsString();
                if (!string.IsNullOrWhiteSpace(text)) choices.Add(WhitespaceRegex.Replace(text, " ").Trim());
            }
            catch { }
        }

        return choices;
    }

    public static List<string> ReadAllAddonStrings(IntPtr addonAddress)
    {
        List<string> values = [];
        if (addonAddress == IntPtr.Zero) return values;
        var addon = (AtkUnitBase*)addonAddress;
        if (addon is null || addon->AtkValues is null) return values;

        for (var i = 0; i < addon->AtkValuesCount; i++)
        {
            try
            {
                var text = addon->AtkValues[i].GetValueAsString();
                if (!string.IsNullOrWhiteSpace(text)) values.Add(WhitespaceRegex.Replace(text, " ").Trim());
            }
            catch { }
        }

        return values;
    }

    public static List<SharedFateProgressDetector.PositionedText> ReadAllVisibleTextNodes(IntPtr addonAddress)
    {
        List<SharedFateProgressDetector.PositionedText> nodes = [];
        if (addonAddress == IntPtr.Zero) return [];
        var addon = (AtkUnitBase*)addonAddress;
        if (addon is null || addon->UldManager.NodeList is null) return [];

        HashSet<nint> visited = [];
        CollectVisibleTextNodes(&addon->UldManager, nodes, visited);
        return nodes;
    }

    private static void CollectVisibleTextNodes(
        AtkUldManager* manager,
        List<SharedFateProgressDetector.PositionedText> nodes,
        HashSet<nint> visited)
    {
        if (manager is null || manager->NodeList is null) return;

        for (var i = 0; i < manager->NodeListCount; i++)
        {
            try
            {
                var node = manager->NodeList[i];
                if (node is null || !visited.Add((nint)node)) continue;
                if (node->Type == NodeType.Text && node->IsVisible())
                {
                    var textNode = (AtkTextNode*)node;
                    var text = textNode->NodeText.ExtractText();
                    if (!string.IsNullOrWhiteSpace(text))
                        nodes.Add(new(node->ScreenX, node->ScreenY, WhitespaceRegex.Replace(text, " ").Trim()));
                }

                if ((ushort)node->Type >= 1000)
                {
                    var componentNode = (AtkComponentNode*)node;
                    if (componentNode->Component is not null)
                        CollectVisibleTextNodes(&componentNode->Component->UldManager, nodes, visited);
                }
            }
            catch { }
        }
    }

    public static void FireCallbackInt(IntPtr addonAddress, int value)
    {
        if (addonAddress == IntPtr.Zero) return;
        var unit = (AtkUnitBase*)addonAddress;
        try
        {
            unit->FireCallbackInt(value);
        }
        catch { }
    }

    public static void ClickTalkAddon(IntPtr addonAddress)
    {
        FireCallbackInt(addonAddress, 0);
    }

}
