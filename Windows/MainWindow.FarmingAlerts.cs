using System.Diagnostics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using iFate.Services;
using Lumina.Excel.Sheets;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly HashSet<ulong> farmingAlertedStaff = [];
    private string farmingInviteKey = "";
    private DateTime farmingInviteAfter;
    private DateTime farmingInviteExpires;
    private ushort farmingInviteAddon;
    private bool farmingInviteDeclined;

    private unsafe void TickFarmingAlerts()
    {
        if (this.farmingRun is not { IsPaused: false }) { this.farmingInviteKey = ""; return; }
        var s = this.configuration.FarmingRun;
        foreach (var player in this.objectTable.OfType<IPlayerCharacter>().Where(p => p.OnlineStatus.RowId is >= 1 and <= 3))
        {
            if (!this.farmingAlertedStaff.Add(player.GameObjectId)) continue;
            var text = $"Staff character nearby: {player.Name}.";
            if (s.StaffToast) this.ShowToast(text, 10000);
            if (s.StaffChatAlert) this.chatGui.Print($"[iFate] {text}");
            if (s.StaffSound)
            {
                var count = Math.Clamp(s.StaffBeepCount, 1, 10); var frequency = Math.Clamp(s.StaffBeepFrequency, 37, 32767); var duration = Math.Clamp(s.StaffBeepMilliseconds, 50, 1000);
                _ = Task.Run(() => { try { for (var i = 0; i < count; i++) Console.Beep(frequency, duration); } catch { } });
            }
            if (s.StaffPause || s.StaffCloseGame) this.PauseFarmingRun();
            foreach (var command in s.StaffCommands.Take(10)) if (IsFarmingCommand(command)) this.TryExecuteGameCommand(command.Trim());
            if (s.StaffCloseGame) Process.GetCurrentProcess().Kill();
        }
        if (this.farmingRun is not { IsPaused: false } || !s.DeclinePartyInvites) return;
        var info = InfoProxyPartyInvite.Instance();
        var addon = (AddonSelectYesno*)(nint)this.gameGui.GetAddonByName("SelectYesno");
        if (info == null || addon == null || !addon->IsVisible || !AddonInterop.IsAddonFullyLoadedAndReady((nint)addon)) { if (DateTime.UtcNow > this.farmingInviteExpires) this.farmingInviteKey = ""; return; }
        var name = info->InviterName.ToString();
        var world = this.dataManager.GetExcelSheet<World>().GetRowOrDefault(info->InviterWorldId)?.Name.ToString() ?? "";
        if (name.Length == 0) return;
        var prompt = AddonInterop.ReadYesNoPrompt((nint)addon) ?? "";
        if (!prompt.Contains(name, StringComparison.Ordinal)) return;
        var join = this.FarmingInvitePromptMatches(120, prompt);
        var confirm = this.FarmingInvitePromptMatches(121, prompt);
        var key = $"{name}@{world}:{info->InviteTime}";
        var now = DateTime.UtcNow;
        if (join && this.farmingInviteKey != key)
        {
            this.farmingInviteKey = key; this.farmingInviteAddon = addon->Id; this.farmingInviteDeclined = false;
            var min = Math.Clamp(s.InviteDelayMinimumSeconds, 0, 60); var max = Math.Clamp(s.InviteDelayMaximumSeconds, min, 60);
            this.farmingInviteAfter = now.AddSeconds(Random.Shared.Next(min, max + 1)); this.farmingInviteExpires = now.AddSeconds(90);
        }
        if (this.farmingInviteKey != key || now < this.farmingInviteAfter || now > this.farmingInviteExpires) return;
        if (join && !this.farmingInviteDeclined && addon->Id == this.farmingInviteAddon)
        {
            if (!FarmingNativeUi.Click((FFXIVClientStructs.FFXIV.Component.GUI.AtkUnitBase*)addon, addon->NoButton)) return;
            this.farmingInviteDeclined = true; this.farmingInviteAfter = now.AddSeconds(1); return;
        }
        if (!confirm || !this.farmingInviteDeclined) return;
        if (!FarmingNativeUi.Click((FFXIVClientStructs.FFXIV.Component.GUI.AtkUnitBase*)addon, addon->YesButton)) return;
        this.farmingInviteExpires = now; this.farmingInviteKey = "";
        if (!s.ReplyToInvites) return;
        var message = s.InviteReplyMessage.Replace("{name}", name).Replace("{world}", world).Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (message.Length == 0 || message.Length > 400 || message.StartsWith('/')) return;
        var commandText = s.InviteReplyChannel switch { "say" => "/say ", "yell" => "/yell ", _ => $"/tell {name}{(world.Length > 0 ? "@" + world : "")} " };
        this.TryExecuteGameCommand(commandText + message);
    }

    private bool FarmingInvitePromptMatches(uint rowId, string prompt)
    {
        var row = this.dataManager.GetExcelSheet<Addon>().GetRowOrDefault(rowId);
        if (!row.HasValue) return false;
        // Match the game's localised literal text around its player-name payload, never an arbitrary Yes/No dialog.
        var literals = row.Value.Text.Where(p => p.Type == Lumina.Text.ReadOnly.ReadOnlySePayloadType.Text)
            .Select(p => System.Text.Encoding.UTF8.GetString(p.Body.Span)).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
        return literals.Length > 0 && literals.All(p => prompt.Contains(p.Trim(), StringComparison.Ordinal));
    }

    private static bool IsFarmingCommand(string command) => !string.IsNullOrWhiteSpace(command) && command.TrimStart().StartsWith('/') && !command.Contains('\n') && !command.Contains('\r') && command.Length <= 500;

    private void DrawFarmingAlertSettings()
    {
        var s = this.configuration.FarmingRun; var changed = false;
        bool Toggle(string label, bool value, Action<bool> set) { if (!ImGui.Checkbox(this.FarmingLabel(label), ref value)) return false; set(value); return true; }
        bool Number(string label, int value, int min, int max, Action<int> set) { if (!ImGui.InputInt(this.FarmingLabel(label), ref value)) return false; set(Math.Clamp(value, min, max)); return true; }
        changed |= Toggle("Decline party invites during a run", s.DeclinePartyInvites, v => s.DeclinePartyInvites = v);
        changed |= Number("Minimum invite delay seconds", s.InviteDelayMinimumSeconds, 0, 60, v => s.InviteDelayMinimumSeconds = v);
        changed |= Number("Maximum invite delay seconds", s.InviteDelayMaximumSeconds, s.InviteDelayMinimumSeconds, 60, v => s.InviteDelayMaximumSeconds = v);
        changed |= Toggle("Send a reply after declining", s.ReplyToInvites, v => s.ReplyToInvites = v);
        var channel = s.InviteReplyChannel == "say" ? 1 : s.InviteReplyChannel == "yell" ? 2 : 0;
        if (ImGui.Combo(this.FarmingLabel("Reply channel"), ref channel, this.FarmingChoices("Tell\0Say\0Yell\0"))) { s.InviteReplyChannel = channel == 1 ? "say" : channel == 2 ? "yell" : "tell"; changed = true; }
        var message = s.InviteReplyMessage; if (ImGui.InputText(this.FarmingLabel("Reply ({name}, {world})"), ref message, 400)) { s.InviteReplyMessage = message; changed = true; }
        changed |= Toggle("Pause when staff are nearby", s.StaffPause, v => s.StaffPause = v);
        changed |= Toggle("Staff toast", s.StaffToast, v => s.StaffToast = v);
        changed |= Toggle("Staff alert in local chat log", s.StaffChatAlert, v => s.StaffChatAlert = v);
        changed |= Toggle("Staff alert beeps", s.StaffSound, v => s.StaffSound = v);
        changed |= Number("Beep count", s.StaffBeepCount, 1, 10, v => s.StaffBeepCount = v);
        changed |= Number("Beep duration milliseconds", s.StaffBeepMilliseconds, 50, 1000, v => s.StaffBeepMilliseconds = v);
        changed |= Number("Beep frequency Hz", s.StaffBeepFrequency, 37, 32767, v => s.StaffBeepFrequency = v);
        changed |= Toggle("Close game when staff are nearby", s.StaffCloseGame, v => s.StaffCloseGame = v);
        for (var i = 0; i < s.StaffCommands.Count; i++) { var command = s.StaffCommands[i]; if (ImGui.InputText($"Staff command {i + 1}", ref command, 500)) { s.StaffCommands[i] = command; changed = true; } }
        if (s.StaffCommands.Count < 10 && ImGui.Button(this.FarmingLabel("Add staff alert command"))) { s.StaffCommands.Add(""); changed = true; }
        if (changed) this.configuration.Save();
    }
}
