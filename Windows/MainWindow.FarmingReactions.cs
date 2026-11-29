using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using iFate.Services;
using Lumina.Excel.Sheets;

namespace iFate.Windows;
public sealed partial class MainWindow
{
    private readonly Dictionary<string, DateTime> farmingReactionLast = [];
    private readonly HashSet<string> farmingReactionTimelineFired = [];
    private string farmingReactionEncounter = "";
    private DateTime farmingReactionHoldUntil;
    private string farmingReactionStatus = "No reaction has fired.";

    private void TickFarmingReactionRules(DateTime now)
    {
        var settings = this.configuration.FarmingRun;
        var encounter = this.activeFateInteraction;
        var player = this.objectTable.LocalPlayer;
        if (!settings.ReactionRulesEnabled || encounter is null || player is null || player.IsDead
            || !this.condition[ConditionFlag.InCombat] || this.IsAutomationSafetyLockoutActive()) return;
        var fate = this.GetLiveFateByKey(encounter.FateKey);
        if (fate is null || fate.State != Dalamud.Game.ClientState.Fates.FateState.Running) return;
        var key = $"{this.clientState.TerritoryType}:{fate.FateId}:{fate.StartTimeEpoch}";
        if (this.farmingReactionEncounter != key)
        { this.farmingReactionEncounter = key; this.farmingReactionLast.Clear(); this.farmingReactionTimelineFired.Clear(); this.farmingReactionHoldUntil = DateTime.MinValue; }
        var target = this.targetManager.Target as IBattleChara;
        var context = new FarmingReactionContext(player.ClassJob.RowId, fate.FateId,
            player.MaxHp > 0 ? (float)player.CurrentHp / player.MaxHp : 1,
            target is { MaxHp: > 0, IsDead: false } ? (float)target.CurrentHp / target.MaxHp : null,
            target is { IsCasting: true } ? target.CastActionId : 0,
            player.StatusList.Select(s => s.StatusId).ToHashSet(),
            fate.StartTimeEpoch > 0 ? now.Subtract(DateTimeOffset.FromUnixTimeSeconds(fate.StartTimeEpoch).UtcDateTime).TotalSeconds : -1);
        foreach (var rule in settings.ReactionRules.Take(100))
        {
            if (!FarmingReactionPolicy.Matches(rule, context)
                || rule.Condition == FarmingReactionCondition.FateElapsed && this.farmingReactionTimelineFired.Contains(rule.Id)
                || this.farmingReactionLast.TryGetValue(rule.Id, out var last) && (now - last).TotalSeconds < Math.Clamp(rule.CooldownSeconds, 5, 3600)) continue;
            var accepted = false;
            if (rule.Action == FarmingReactionAction.Alert) { this.ShowToast(rule.Name, 4000); accepted = true; }
            else if (rule.Action == FarmingReactionAction.RotationSolverSpecial && encounter.RotationSolverCombatActive
                && now >= this.farmingReactionHoldUntil && this.rotationSolverIpc.GetSupportedSpecialCommands().Contains(rule.Special))
            {
                var intent = new JobCombatIntent(JobCombatPattern.SingleTarget, rule.Name, rule.Special, 60, Math.Clamp(rule.DurationSeconds, 1, 10), Math.Clamp(rule.CooldownSeconds, 5, 3600));
                if (encounter.JobCombatRequests.CanRequest(intent, now))
                    accepted = this.rotationSolverIpc.TryRequestSpecial(rule.Special, intent.Duration);
                if (accepted)
                { encounter.JobCombatRequests.Accepted(intent, now); this.farmingReactionHoldUntil = now.AddSeconds(intent.Duration); }
            }
            if (!accepted) continue;
            this.farmingReactionLast[rule.Id] = now;
            if (rule.Condition == FarmingReactionCondition.FateElapsed) this.farmingReactionTimelineFired.Add(rule.Id);
            this.farmingReactionStatus = $"{rule.Name}: {rule.Action} at {now:HH:mm:ss}";
            this.pluginLog.Information("Farming reaction: {Reaction}", this.farmingReactionStatus);
        }
    }

    private void DrawFarmingReactionRules()
    {
        if (!ImGui.CollapsingHeader("Conditional combat reactions")) return;
        var settings = this.configuration.FarmingRun; var changed = false;
        var enabled = settings.ReactionRulesEnabled;
        if (ImGui.Checkbox("Enable configured reactions during managed FATE combat", ref enabled)) { settings.ReactionRulesEnabled = enabled; changed = true; }
        ImGui.TextWrapped(this.farmingReactionStatus);
        ImGui.TextWrapped("Rules run in list order. Alerts work with every engine. Special requests require active RSR; choices come from its loaded version. Skill execution stays with your rotation engine. Elapsed rules use the FATE's start time and a five-second window.");
        ImGui.BeginDisabled(this.farmingRun is not null);
        var specials = this.rotationSolverIpc.GetSupportedSpecialCommands();
        for (var i = 0; i < settings.ReactionRules.Count; i++)
        {
            var rule = settings.ReactionRules[i]; ImGui.PushID(i);
            var on = rule.Enabled; if (ImGui.Checkbox("Enabled", ref on)) { rule.Enabled = on; changed = true; }
            var name = rule.Name; if (ImGui.InputText("Name", ref name, 120)) { rule.Name = name; changed = true; }
            var current = rule.JobId == 0 ? "Any combat job" : this.dataManager.GetExcelSheet<ClassJob>().GetRowOrDefault(rule.JobId)?.Abbreviation.ToString() ?? "Unavailable job";
            if (ImGui.BeginCombo("Job", current))
            {
                if (ImGui.Selectable("Any combat job", rule.JobId == 0)) { rule.JobId = 0; changed = true; }
                foreach (var job in this.dataManager.GetExcelSheet<ClassJob>().Where(j => j.Role != 0))
                    if (ImGui.Selectable($"{job.Abbreviation}##{job.RowId}", rule.JobId == job.RowId)) { rule.JobId = job.RowId; changed = true; }
                ImGui.EndCombo();
            }
            var fateId = (int)rule.FateId; if (ImGui.InputInt("FATE ID (0 = any)", ref fateId)) { rule.FateId = (uint)Math.Max(0, fateId); changed = true; }
            var condition = (int)rule.Condition;
            if (ImGui.Combo("Condition", ref condition, "Self HP below %\0Target HP below %\0Target casting action ID\0Self has status ID\0Seconds after FATE starts\0")) { rule.Condition = (FarmingReactionCondition)condition; changed = true; }
            var value = (int)Math.Min(int.MaxValue, rule.Value); if (ImGui.InputInt("Threshold / ID / seconds", ref value)) { rule.Value = (uint)Math.Max(0, value); changed = true; }
            var action = (int)rule.Action; if (ImGui.Combo("Action", ref action, "Show alert\0Request RSR special\0")) { rule.Action = (FarmingReactionAction)action; changed = true; }
            if (rule.Action == FarmingReactionAction.RotationSolverSpecial)
            {
                if (ImGui.BeginCombo("RSR special", rule.Special))
                { foreach (var special in specials) if (ImGui.Selectable(special, special == rule.Special)) { rule.Special = special; changed = true; } ImGui.EndCombo(); }
                var duration = rule.DurationSeconds; if (ImGui.SliderInt("Duration seconds", ref duration, 1, 10)) { rule.DurationSeconds = duration; changed = true; }
                if (specials.Length == 0) ImGui.TextWrapped("RSR special commands are unavailable; this action will not run.");
            }
            var cooldown = rule.CooldownSeconds; if (ImGui.InputInt("Cooldown seconds", ref cooldown)) { rule.CooldownSeconds = Math.Clamp(cooldown, 5, 3600); changed = true; }
            if (ImGui.SmallButton("Remove rule")) { settings.ReactionRules.RemoveAt(i--); changed = true; }
            ImGui.Separator(); ImGui.PopID();
        }
        if (settings.ReactionRules.Count < 100 && ImGui.Button("Add reaction rule")) { settings.ReactionRules.Add(new()); changed = true; }
        ImGui.EndDisabled();
        if (changed) this.configuration.Save();
    }
}
