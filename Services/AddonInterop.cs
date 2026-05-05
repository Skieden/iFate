using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using System.Runtime.CompilerServices;

namespace iFate.Services;

internal static unsafe class AddonInterop
{
    private static readonly Regex WhitespaceRegex = new("\\s+", RegexOptions.Compiled);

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
            if (addon->PromptText != null)
            {
                var raw = addon->PromptText->NodeText.ExtractText();
                if (!string.IsNullOrWhiteSpace(raw))
                    return WhitespaceRegex.Replace(raw, " ").Trim();
            }
        }
        catch { }

        return ReadAddonString(addonAddress, 0);
    }

    public static string? ReadAddonString(IntPtr addonAddress, int index)
    {
        if (addonAddress == IntPtr.Zero) return null;
        var addon = (AtkUnitBase*)addonAddress;
        if (addon == null || addon->AtkValues == null || index < 0 || index >= addon->AtkValuesCount)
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
        var choices = new List<string>();
        if (addonAddress == IntPtr.Zero) return choices;
        var addon = (AtkUnitBase*)addonAddress;
        if (addon == null || addon->AtkValues == null) return choices;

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
        var choices = new List<string>();
        if (addonAddress == IntPtr.Zero) return choices;
        var addon = (AtkUnitBase*)addonAddress;
        if (addon == null || addon->AtkValues == null || addon->AtkValuesCount <= 5) return choices;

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

    public static int GetAtkValuesCount(IntPtr addonAddress)
    {
        if (addonAddress == IntPtr.Zero) return 0;
        var addon = (AtkUnitBase*)addonAddress;
        try
        {
            return addon->AtkValuesCount;
        }
        catch
        {
            return 0;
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
        if (addonAddress == IntPtr.Zero) return;
        var addon = (AtkUnitBase*)addonAddress;
        try
        {
            AtkEvent* atkEvent = stackalloc AtkEvent[1];
            *atkEvent = new AtkEvent
            {
                Listener = (AtkEventListener*)addon,
                Target = &AtkStage.Instance()->AtkEventTarget,
                Param = 0,
                NextEvent = null,
            };

            AtkEventData* eventData = stackalloc AtkEventData[1];
            Unsafe.InitBlockUnaligned(eventData, 0, (uint)Unsafe.SizeOf<AtkEventData>());

            addon->ReceiveEvent((AtkEventType)3, 0, atkEvent, eventData);
            addon->ReceiveEvent((AtkEventType)9, 0, atkEvent, eventData);
            addon->ReceiveEvent((AtkEventType)4, 0, atkEvent, eventData);
        }
        catch { }
    }

}
