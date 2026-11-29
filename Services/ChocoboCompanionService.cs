using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace iFate.Services;

internal sealed unsafe class ChocoboCompanionService : IDisposable
{
    private readonly ChocoboCompanionController controller = new();
    private readonly Dictionary<CompanionStance, uint> commands = [];
    private readonly IPluginLog log;
    private readonly IDataManager data;
    private uint greensId;
    private uint unlockLink;
    private DateTime nextTick;
    private DateTime nextStance;
    private int stanceAttempts;
    private uint territory;
    private ulong character;
    private CompanionStance previousDesired;
    private int lastWarning = int.MaxValue;
    private bool disposed;
    private readonly CompanionStanceRequest stanceRequest = new();
    public string StanceStatus => this.stanceRequest.Status;
    public string ActualStance => this.commands.FirstOrDefault(c => c.Value == this.CurrentCommand).Value == 0 ? "Unknown" : this.commands.First(c => c.Value == this.CurrentCommand).Key.ToString();
    public bool Active { get; private set; }
    public string Summary { get; private set; } = "Companion: waiting";
    public string BlockedReason => this.controller.BlockedReason;
    public bool Pending => this.controller.Pending;
    public DateTime LastSuccess => this.controller.LastSuccess;
    public int Greens { get; private set; }
    public float Duration { get; private set; }
    public uint CurrentCommand { get; private set; }
    public CompanionStance Desired { get; private set; }
    public HudProgressLine Progress { get; private set; } = HudProgressFormatting.Companion(0, 0, 0, 0, false);
    public bool ProgressMatches(ulong contentId) => contentId != 0 && contentId == this.character;

    public ChocoboCompanionService(IDataManager data, IPluginLog log)
    {
        this.log = log;
        this.data = data;
    }

    private void ResolveGameData()
    {
        // Row identities verified in the installed game data. Refuse missing/incompatible rows.
        var item = this.data.GetExcelSheet<Item>().GetRowOrDefault(4868);
        if (item is { } greens && greens.ItemAction.RowId != 0) this.greensId = greens.RowId;
        foreach (var (stance, id) in new[] { (CompanionStance.Free, 4u), (CompanionStance.Defender, 5u),
            (CompanionStance.Attacker, 6u), (CompanionStance.Healer, 7u) })
        {
            var row = this.data.GetExcelSheet<BuddyAction>().GetRowOrDefault(id);
            if (row is not { } action || action.UnlockLink == 0) continue;
            this.commands[stance] = id; this.unlockLink = action.UnlockLink;
        }
    }

    public void Tick(ChocoboCompanionSettings settings, bool running, bool ready, uint zone, ulong contentId, byte role, bool progressionLoaded, bool summonOnly = false)
    {
        if (this.disposed) return;
        var now = DateTime.UtcNow;
        if (now < this.nextTick) return;
        this.nextTick = now.AddSeconds(1);
        if (zone != this.territory || contentId != this.character)
        { this.Reset(); this.territory = zone; this.character = contentId; }
        if (this.greensId == 0) this.ResolveGameData();
        var progressUi = UIState.Instance();
        if (progressionLoaded && contentId != 0 && progressUi != null && this.unlockLink != 0 && progressUi->IsUnlockLinkUnlocked(this.unlockLink))
        {
            var progress = progressUi->Buddy.CompanionInfo;
            var required = this.data.GetExcelSheet<BuddyRank>().GetRowOrDefault(progress.Rank)?.ExpRequired ?? 0;
            this.Progress = HudProgressFormatting.Companion(progress.Rank, progress.Stars, progress.CurrentXP, required, true);
        }
        else this.Progress = HudProgressFormatting.Companion(0, 0, 0, 0, false);
        if (!ready) { this.Summary = "Companion: actions currently restricted"; return; }
        if (this.greensId == 0) this.ResolveGameData();
        var ui = UIState.Instance();
        var manager = ActionManager.Instance();
        var inventory = InventoryManager.Instance();
        if (ui == null || manager == null || inventory == null || this.greensId == 0 || this.unlockLink == 0)
        { this.Summary = "Companion: native state or verified game data unavailable"; return; }
        var info = ui->Buddy.CompanionInfo;
        var active = info.Companion != null && info.TimeLeft > 0 && info.Companion->CurrentHealth > 0;
        this.Duration = Math.Max(0, info.TimeLeft);
        this.CurrentCommand = info.ActiveCommand;
        this.Greens = inventory->GetInventoryItemCount(this.greensId);
        this.Desired = ChocoboCompanionController.Desired(settings, role);
        this.Active = active;
        this.stanceRequest.Observe(info.ActiveCommand, active, now);
        this.Summary = $"Companion: {(active ? "Active" : "Absent")} | {this.ActualStance} | {(int)this.Duration / 60}m {(int)this.Duration % 60:00}s | Greens: {this.Greens}";
        if (!running || !settings.Enabled || summonOnly && active && !this.controller.Pending) return;
        var unlocked = ui->IsUnlockLinkUnlocked(this.unlockLink);
        var permitted = unlocked && manager->GetActionStatus(ActionType.Item, this.greensId) == 0;
        var lastSuccess = this.controller.LastSuccess;
        if (this.controller.ShouldUse(settings, running, permitted, active, info.TimeLeft, this.Greens, now))
        {
            var accepted = manager->UseAction(ActionType.Item, this.greensId, 0xE0000000, 65535);
            this.controller.Requested(accepted, info.TimeLeft, now);
            this.log.Information("Companion Greens request accepted={Accepted}; remaining={Duration}, stock={Stock}; awaiting native confirmation.", accepted, info.TimeLeft, this.Greens);
        }
        if (this.controller.LastSuccess != lastSuccess)
            this.log.Information("Companion summon/renewal confirmed from native duration: {Duration}s, Greens={Stock}.", info.TimeLeft, this.Greens);
        if (settings.Notifications && this.Greens <= Math.Max(0, settings.LowStock) && this.Greens != this.lastWarning)
        { this.lastWarning = this.Greens; this.log.Warning("Companion Gysahl Greens stock: {Count}.", this.Greens); }
        if (this.Greens > settings.LowStock) this.lastWarning = int.MaxValue;
        if (this.previousDesired != this.Desired || !active)
        { this.previousDesired = this.Desired; this.stanceAttempts = 0; }
        if (active && !this.controller.Pending && this.commands.TryGetValue(this.Desired, out var command)
            && info.ActiveCommand != command && now >= this.nextStance && this.stanceAttempts < 3)
        {
            this.nextStance = now.AddSeconds(10);
            if (manager->GetActionStatus(ActionType.BuddyAction, command) == 0)
            { this.stanceAttempts++; _ = manager->UseAction(ActionType.BuddyAction, command); }
        }
        var stanceName = this.commands.FirstOrDefault(c => c.Value == info.ActiveCommand).Key.ToString();
        this.Summary = $"Companion: {(active ? "Active" : "Absent")} | {stanceName} | {(int)this.Duration / 60}m {(int)this.Duration % 60:00}s | Greens: {this.Greens}";
    }
    public bool RequestStance(CompanionStance stance, bool ready)
    {
        this.stanceRequest.Clear("Companion commands are currently restricted");
        if (this.disposed || !ready) return false;
        if (this.greensId == 0) this.ResolveGameData();
        if (stance == CompanionStance.Unchanged) { this.stanceRequest.Clear("Leaving companion stance unchanged"); return true; }
        if (!this.commands.TryGetValue(stance, out var command)) { this.stanceRequest.Clear("No valid companion stance command"); return false; }
        var ui = UIState.Instance();
        var manager = ActionManager.Instance();
        if (ui == null || manager == null || ui->Buddy.CompanionInfo.Companion == null
            || ui->Buddy.CompanionInfo.TimeLeft <= 0 || ui->Buddy.CompanionInfo.Companion->CurrentHealth == 0)
        { this.stanceRequest.Clear("Summon a living companion first; stance preference saved"); return false; }
        this.CurrentCommand = ui->Buddy.CompanionInfo.ActiveCommand;
        if (this.CurrentCommand == command) { this.stanceRequest.Clear("Selected stance is already active"); return true; }
        if (manager->GetActionStatus(ActionType.BuddyAction, command) != 0
            || !manager->UseAction(ActionType.BuddyAction, command))
        { this.stanceRequest.Clear("Game rejected the stance command; select again to retry"); return false; }
        this.stanceRequest.Begin(command, DateTime.UtcNow);
        this.nextStance = DateTime.UtcNow.AddSeconds(10);
        this.stanceAttempts = 0;
        this.nextTick = default;
        this.log.Information("Companion stance requested: {Stance}; waiting for native command {Command} confirmation.", stance, command);
        return true;
    }    public void Reset() { this.Progress = HudProgressFormatting.Companion(0, 0, 0, 0, false); this.Active = false; this.CurrentCommand = 0; this.stanceRequest.Clear("Choose a stance to apply it now"); this.controller.Reset(); this.stanceAttempts = 0; this.nextStance = default; }
    public void Dispose() { this.disposed = true; this.Reset(); }
}
