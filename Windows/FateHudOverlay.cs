using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Dalamud.Interface.Textures;
using iFate.Services;

namespace iFate.Windows;

public sealed record HudOverlaySnapshot(
    int FateCount,
    bool HasLiveData,
    bool IsRouteActive,
    bool IsCombatActive,
    string? FocusedFateName,
    float FocusedFateDistance,
    bool ShowHud)
{
    public IReadOnlyList<FateQuickEntry> Entries { get; init; } = [];
    public int TotalFates { get; init; }
    public string Currency { get; init; } = string.Empty;
    public string ActionStatus { get; init; } = string.Empty;
    public bool ForlornNearby { get; init; }
    public bool IsFarmingRunning { get; init; }
    public bool IsFarmingPaused { get; init; }
    public HudProgressLine CharacterProgress { get; init; }
    public HudProgressLine RankProgress { get; init; }
    public HudProgressLine CompanionProgress { get; init; }
}

public sealed class FateHudOverlay : Window
{
    private readonly Configuration configuration;
    private readonly IPluginLog pluginLog;
    private readonly ITextureProvider textureProvider;
    private readonly Action<string, bool> activateFate;
    private readonly Action startFarming;
    private readonly Action stopFarming;
    private HudOverlaySnapshot snapshot = new(0, false, false, false, null, 0f, false);

    public FateHudOverlay(Configuration configuration, IPluginLog pluginLog, ITextureProvider textureProvider, Action<string, bool> activateFate, Action startFarming, Action stopFarming)
        : base("iFate HUD##FateHudOverlay", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.AlwaysAutoResize, true)
    {
        this.configuration = configuration;
        this.pluginLog = pluginLog;
        this.textureProvider = textureProvider;
        this.activateFate = activateFate;
        this.startFarming = startFarming;
        this.stopFarming = stopFarming;
        this.RespectCloseHotkey = false;
        this.IsOpen = false;
    }

    public void UpdateSnapshot(HudOverlaySnapshot newSnapshot)
    {
        this.snapshot = newSnapshot;
        this.IsOpen = newSnapshot.ShowHud && newSnapshot.HasLiveData;
    }

    public override void PreDraw()
    {
        var screenWidth = ImGui.GetIO().DisplaySize.X;
        var padding = 12f * ImGui.GetIO().FontGlobalScale;
        var width = Math.Max(1, Math.Min(420 * Math.Max(1, ImGui.GetFontSize() / 13), screenWidth - padding * 2));
        ImGui.SetNextWindowSize(new Vector2(width, 0), ImGuiCond.Always);
        ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0), new Vector2(width, Math.Max(1, ImGui.GetIO().DisplaySize.Y - padding * 2)));
        ImGui.SetNextWindowPos(new Vector2(screenWidth - padding, padding), ImGuiCond.FirstUseEver, new Vector2(1f, 0f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(6, 5));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(5, 3));
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(3, 1));
    }

    public override void PostDraw() => ImGui.PopStyleVar(3);

    public override void Draw()
    {
        if (!this.snapshot.HasLiveData)
        {
            return;
        }
        var screen = ImGui.GetIO().DisplaySize;
        var maximumPosition = Vector2.Max(Vector2.Zero, screen - ImGui.GetWindowSize());
        var position = ImGui.GetWindowPos();
        var visiblePosition = Vector2.Clamp(position, Vector2.Zero, maximumPosition);
        if (visiblePosition != position) ImGui.SetWindowPos(visiblePosition);

        var colorActive = new Vector4(0.44f, 0.86f, 0.58f, 0.92f);
        var colorInactive = new Vector4(0.68f, 0.68f, 0.74f, 0.70f);
        var colorAccent = new Vector4(0.95f, 0.82f, 0.42f, 0.92f);

        ImGui.TextColored(colorAccent, "iFate");
        ImGui.SameLine();
        ImGui.TextColored(this.snapshot.TotalFates > 0 ? colorActive : colorInactive, $"{this.snapshot.TotalFates} live");
        ImGui.SameLine();
        ImGui.BeginDisabled(this.snapshot.IsFarmingRunning);
        try
        {
            if (ImGui.SmallButton(this.snapshot.IsFarmingPaused ? "Resume##hudStart" : "Start##hudStart")) this.startFarming();
        }
        finally { ImGui.EndDisabled(); }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Start your configured farming plan, or resume a paused run.");
        ImGui.SameLine();
        if (ImGui.SmallButton("Stop##hudStop")) this.stopFarming();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Stop farming, combat, routes, shopping and pending breaks immediately.");

        ImGui.SameLine();
        if (ImGui.SmallButton("...##hudOptions")) ImGui.OpenPopup("hudOptions");
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Sort and Relic settings");
        if (ImGui.BeginPopup("hudOptions"))
        {
            try
            {
                var sort = (int)this.configuration.HudFateSort;
                if (ImGui.Combo("Sort", ref sort, "Recommended\0Bonus then time\0Time remaining\0Progress\0Distance\0Level\0"))
                { this.configuration.HudFateSort = (FateQuickSort)sort; this.configuration.Save(); }
                var relic = this.configuration.EnableRelicBookDialogAutomation;
                if (ImGui.Checkbox("Relic automation", ref relic))
                { this.configuration.EnableRelicBookDialogAutomation = relic; this.configuration.Save(); }
            }
            finally { ImGui.EndPopup(); }
        }
        DrawProgress(this.snapshot.CharacterProgress, colorActive);
        DrawProgress(this.snapshot.RankProgress, colorAccent);
        DrawProgress(this.snapshot.CompanionProgress, colorActive);
        if (this.snapshot.ForlornNearby) ImGui.TextColored(colorAccent, "Forlorn nearby");
        if (this.configuration.HudShowCurrency && this.snapshot.Currency.Length > 0)
            ImGui.TextWrapped(this.snapshot.Currency);

        DrawEntries(this.snapshot, this.configuration, this.textureProvider, this.activateFate);

        if (this.snapshot.ActionStatus.Length > 0)
        {
            ImGui.TextUnformatted(FitText(this.snapshot.ActionStatus, ImGui.GetContentRegionAvail().X));
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.snapshot.ActionStatus);
        }
    }

    private static void DrawProgress(HudProgressLine line, Vector4 color)
    {
        if (string.IsNullOrEmpty(line.Label)) return;
        ImGui.TextWrapped(line.Label);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(line.Details);
        if (line.Fraction is { } fraction)
        {
            ImGui.PushStyleColor(ImGuiCol.PlotHistogram, color);
            try { ImGui.ProgressBar(fraction, new Vector2(-1, 4), ""); }
            finally { ImGui.PopStyleColor(); }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(line.Details);
        }
    }

    private static string FitText(string text, float width)
    {
        text = text.Replace('\r', ' ').Replace('\n', ' ');
        if (ImGui.CalcTextSize(text).X <= width) return text;
        var starts = System.Globalization.StringInfo.ParseCombiningCharacters(text);
        var left = 0; var right = starts.Length;
        while (left < right)
        {
            var middle = (left + right + 1) / 2;
            var end = middle == starts.Length ? text.Length : starts[middle];
            if (ImGui.CalcTextSize(text[..end] + "...").X <= width) left = middle; else right = middle - 1;
        }
        return text[..(left == starts.Length ? text.Length : starts[left])] + "...";
    }


    internal static void DrawEntries(HudOverlaySnapshot snapshot, Configuration configuration, ITextureProvider textureProvider, Action<string, bool> activateFate)
    {
        var colorActive = new Vector4(.44f, .86f, .58f, 1);
        var colorInactive = new Vector4(.68f, .68f, .74f, 1);
        var colorAccent = new Vector4(.95f, .82f, .42f, 1);
        var colorCombat = new Vector4(.95f, .42f, .42f, 1);
        if (snapshot.Entries.Count == 0) ImGui.TextColored(colorInactive, "No live FATEs in this area.");
        else if (ImGui.BeginTable("quickFates", 3, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH))
        {
            string Info(FateQuickEntry fate) => $"{FateQuickView.Timer(fate.Waiting ? fate.WaitingSeconds : fate.SecondsRemaining, fate.Waiting)} {fate.Progress:0}% {fate.Distance:0}y";
            var infoWidth = Math.Min(ImGui.GetContentRegionAvail().X * .43f, snapshot.Entries.Max(f => ImGui.CalcTextSize(Info(f)).X) + 4);
            ImGui.TableSetupColumn("FATE", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Time / progress / range", ImGuiTableColumnFlags.WidthFixed, infoWidth);
            ImGui.TableSetupColumn("Go", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("Go").X + ImGui.GetStyle().FramePadding.X * 2);
            foreach (var fate in snapshot.Entries)
            {
                ImGui.PushID(fate.Key);
                ImGui.TableNextRow(); ImGui.TableSetColumnIndex(0);
                if (configuration.HudShowCompass) { DrawBearing(fate.Bearing, colorActive); ImGui.SameLine(); }
                if (fate.IconId != 0)
                {
                    var icon = textureProvider.GetFromGameIcon(new GameIconLookup(fate.IconId)).GetWrapOrDefault();
                    if (icon is not null) { ImGui.Image(icon.Handle, new Vector2(ImGui.GetTextLineHeight())); ImGui.SameLine(); }
                }
                if (fate.HasBonus) { ImGui.TextColored(colorAccent, "+"); ImGui.SameLine(); }
                var label = $"Lv.{fate.Level} {fate.Name}";
                if (ImGui.Selectable(FitText(label, ImGui.GetContentRegionAvail().X) + "##map")) activateFate(fate.Key, false);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{label}{(fate.HasBonus ? " · BONUS" : "")}\n{fate.Objective}\n{Info(fate)}{(fate.HandInCount > 0 ? $" · Turned in: {fate.HandInCount}" : "")}\nClick to track and open the map. Go uses iFate's route planner.");
                ImGui.TableSetColumnIndex(1);
                ImGui.TextColored(fate.Waiting ? colorInactive : fate.SecondsRemaining <= 90 ? colorCombat : colorActive,
                    FitText(Info(fate), ImGui.GetContentRegionAvail().X));
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(Info(fate) + (fate.Waiting ? "\nNot started; +time is time observed waiting." : ""));
                ImGui.TableSetColumnIndex(2);
                if (ImGui.SmallButton("Go")) activateFate(fate.Key, true);
                ImGui.PopID();
            }
            ImGui.EndTable();
        }

    }
    private static void DrawBearing(float bearing, Vector4 color)
    {
        var size = ImGui.GetTextLineHeight(); var origin = ImGui.GetCursorScreenPos() + new Vector2(size / 2);
        var direction = new Vector2(MathF.Sin(bearing), -MathF.Cos(bearing));
        var side = new Vector2(-direction.Y, direction.X); var tip = origin + direction * size * .45f;
        var tail = origin - direction * size * .25f; var draw = ImGui.GetWindowDrawList();
        draw.AddTriangleFilled(tip, tail + side * size * .25f, tail - side * size * .25f, ImGui.ColorConvertFloat4ToU32(color));
        ImGui.Dummy(new Vector2(size));
    }
}
