using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using Dalamud.Bindings.ImGui;
using Dalamud.Data;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.NamePlate;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using iFate;
using iFate.Content;
using iFate.Services;
using iFate.Services.Combat;
using iFate.Services.Combat.Backends;
using iFate.Services.Persistence;
using Lumina.Excel.Sheets;
using static iFate.Windows.FateDisplayHelpers;
using Telepo = FFXIVClientStructs.FFXIV.Client.Game.UI.Telepo;

namespace iFate.Windows;

public sealed partial class MainWindow : Window, IDisposable
{
    private void DrawRouteBoard(FateViewModel? selectedFate)
    {
        var compactBoard = this.UseCompactLayout(1120f);
        var height = compactBoard
            ? (this.configuration.CompactWindow ? 248f : 292f)
            : (this.configuration.CompactWindow ? 280f : 330f);
        if (!this.BeginCollapsiblePanel("iFateRouteBoard", "Tracked FATE dossier", new Vector2(0f, height)))
        {
            return;
        }

        if (selectedFate is not null)
        {
            var nearestAetheryte = this.GetNearestAetheryteHint(selectedFate);
            var fateModule = this.ResolveFateModule(selectedFate);
            var arrivalAutomationSummary = this.BuildArrivalAutomationSummary();
            ImGui.TextColored(selectedFate.UrgencyColor, selectedFate.Name);
            ImGui.SameLine(0f, 8f);
            ImGui.TextColored(GetFateTypeColor(selectedFate.Behavior), $"[{selectedFate.FateTypeLabel}]");
            if (!compactBoard)
            {
                ImGui.SameLine(0f, 12f);
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{selectedFate.ZoneName}");
            }
            else
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{selectedFate.ZoneName}");
            }
            ImGui.Spacing();

            if (!compactBoard && ImGui.BeginTable("iFateDossierTable", 2, ImGuiTableFlags.SizingStretchProp))
            {
                ImGui.TableSetupColumn("Sketch", ImGuiTableColumnFlags.WidthFixed, this.configuration.CompactWindow ? 250f : 300f);
                ImGui.TableSetupColumn("Intel", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableNextRow();

                ImGui.TableSetColumnIndex(0);
                this.DrawTacticalSketch(selectedFate);

                ImGui.TableSetColumnIndex(1);
                this.DrawSelectedFateIntelPane(selectedFate, nearestAetheryte, fateModule, arrivalAutomationSummary, this.configuration.CompactWindow ? 178f : 214f);

                ImGui.EndTable();
            }
            else
            {
                this.DrawTacticalSketch(selectedFate);
                ImGui.Spacing();
                this.DrawSelectedFateIntelPane(selectedFate, nearestAetheryte, fateModule, arrivalAutomationSummary, this.configuration.CompactWindow ? 156f : 188f);
            }

            if (!string.IsNullOrWhiteSpace(this.routeActionStatus))
            {
                ImGui.TextColored(this.routeActionStatusColor, this.routeActionStatus);
            }

            ImGui.Spacing();
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Utility actions");
            var actionColumns = compactBoard ? 3 : 6;
            if (ImGui.BeginTable("iFateRouteActions", actionColumns, compactBoard ? ImGuiTableFlags.SizingStretchSame : ImGuiTableFlags.SizingFixedFit))
            {
                ImGui.TableNextRow();
                var compactButtonSize = new Vector2(-1f, 0f);
                var regularButtonSize = new Vector2(68f, 0f);

                ImGui.TableNextColumn();
                if (ImGui.Button("Map", compactBoard ? compactButtonSize : regularButtonSize))
                {
                    this.OpenFateOnMap(selectedFate);
                }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Open the tracked FATE on the in-game map.");

                ImGui.TableNextColumn();
                ImGui.BeginDisabled(nearestAetheryte is null);
                if (ImGui.Button("TP", compactBoard ? compactButtonSize : new Vector2(52f, 0f)) && nearestAetheryte is not null)
                {
                    this.TeleportToNearestAetheryte(nearestAetheryte);
                }
                ImGui.EndDisabled();
                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip(nearestAetheryte is null
                        ? "No unlocked main aetheryte was found for this territory."
                        : $"Teleport to {nearestAetheryte.Name} for {nearestAetheryte.GilCost} gil.");
                }

                ImGui.TableNextColumn();
                if (ImGui.Button("Route", compactBoard ? compactButtonSize : regularButtonSize))
                {
                    this.StartRouteToFate(selectedFate);
                }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Start GBR-style movement to the tracked FATE; auto-route will teleport first when that is the better path.");

                ImGui.TableNextColumn();
                if (ImGui.Button("Share", compactBoard ? compactButtonSize : new Vector2(64f, 0f)))
                {
                    this.ShareFateToChat(selectedFate, includeNearestAetheryte: true);
                }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Share the FATE map link and nearest aetheryte hint to chat.");

                ImGui.TableNextColumn();
                if (this.DrawStopButton("Stop", compactBoard ? compactButtonSize : regularButtonSize))
                {
                    this.StopRouteFromUi();
                }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Stop the current vnavmesh route.");

                ImGui.TableNextColumn();
                if (ImGui.Button("Copy Pin", compactBoard ? compactButtonSize : new Vector2(78f, 0f)))
                {
                    ImGui.SetClipboardText(BuildManualPinCode(selectedFate));
                }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Copy the manual pin for the tracked FATE.");

                ImGui.EndTable();
            }
        }
        else
        {
            ImGui.TextWrapped("Track a FATE to open the tactical dossier here.");
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Best next 3");

        if (this.routeRecommendations.Count == 0)
        {
            ImGui.TextWrapped("No route recommendations available in this territory right now.");
        }
        else
        {
            for (var i = 0; i < this.routeRecommendations.Count; i++)
            {
                var fate = this.routeRecommendations[i];
                ImGui.TextColored(fate.UrgencyColor, $"{i + 1}. {fate.Name}");
                ImGui.SameLine(0f, 8f);
                ImGui.TextColored(GetFateTypeColor(fate.Behavior), $"[{fate.FateTypeLabel}]");
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{fate.DistanceLabel}  |  {fate.TimeRemainingLabel}  |  {BuildShortReason(fate)}");
            }
        }

        EndCollapsiblePanel();
    }

    private void DrawSelectedFateIntelPane(FateViewModel selectedFate, AetheryteRouteHint? nearestAetheryte, FateModuleResolution fateModule, string arrivalAutomationSummary, float paneHeight)
    {
        if (!this.BeginCollapsiblePanel("iFateIntelPane", "Field intel", new Vector2(0f, paneHeight)))
        {
            return;
        }

        ImGui.TextWrapped(BuildRouteSummary(selectedFate));
        ImGui.TextWrapped(BuildEngageSummary(selectedFate));
        ImGui.Spacing();
        ImGui.Text($"Level: {selectedFate.LevelText}");
        ImGui.Text($"Signal: {selectedFate.UrgencyLabel}");
        ImGui.Text($"Progress: {selectedFate.ProgressLabel}");
        ImGui.Text($"Time left: {selectedFate.TimeRemainingLabel}");
        ImGui.Text($"Distance: {selectedFate.DistanceLabel}");
        ImGui.Text($"Status: {selectedFate.StateLabel}");

        var target = this.targetManager.Target;
        if (target is Dalamud.Game.ClientState.Objects.Types.IBattleChara battleTarget)
        {
            var hpPercent = battleTarget.MaxHp > 0 ? (float)battleTarget.CurrentHp / battleTarget.MaxHp * 100f : 0f;
            ImGui.Text($"Target HP: {hpPercent:F1}%% ({battleTarget.Name}: {battleTarget.CurrentHp:N0} / {battleTarget.MaxHp:N0})");
        }
        else if (target is not null)
        {
            ImGui.Text($"Target: {target.Name}");
        }

        ImGui.Text($"Bonus: {(selectedFate.HasBonus ? "Yes" : "No")}");
        ImGui.Text($"Farm lane: {(selectedFate.IsFarmPriority ? "Ready" : "Low")}");
        ImGui.Text($"FATE module: {fateModule.DisplayName}");
        ImGui.TextWrapped(fateModule.Hints.Summary);
        ImGui.TextWrapped(this.BuildFateCombatLearningSummary(selectedFate.Key, selectedFate.Name, selectedFate.TerritoryTypeRowId));
        ImGui.TextWrapped(arrivalAutomationSummary);
        if (nearestAetheryte is not null)
        {
            ImGui.Text($"Nearest aetheryte: {nearestAetheryte.Name}");
            ImGui.SameLine(0f, 8f);
            if (ImGui.SmallButton("TP##FieldIntel"))
            {
                this.TeleportToNearestAetheryte(nearestAetheryte);
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip($"Teleport to {nearestAetheryte.Name} for {nearestAetheryte.GilCost} gil.");
            }
            ImGui.Text($"Teleport cost: {nearestAetheryte.GilCost} gil  |  {nearestAetheryte.WorldDistance:0}y from the FATE");
        }
        else
        {
            ImGui.Text("Nearest aetheryte: no unlocked match found");
        }

        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), BuildManualPinCode(selectedFate));
        EndCollapsiblePanel();
    }

    private void DrawTacticalSketch(FateViewModel fate)
    {
        var paneHeight = this.configuration.CompactWindow ? 178f : 214f;
        if (!this.BeginCollapsiblePanel("iFateSketchPane", "Map preview", new Vector2(0f, paneHeight)))
        {
            return;
        }

        var drawList = ImGui.GetWindowDrawList();
        var origin = ImGui.GetCursorScreenPos();
        var size = new Vector2(MathF.Max(160f, ImGui.GetContentRegionAvail().X), paneHeight - 12f);
        var bottomRight = origin + size;
        var panelFill = ImGui.GetColorU32(new Vector4(0.18f, 0.17f, 0.16f, 0.96f));
        var fill = ImGui.GetColorU32(new Vector4(0.56f, 0.50f, 0.33f, 0.94f));
        var border = ImGui.GetColorU32(new Vector4(0.24f, 0.19f, 0.10f, 1f));
        var grid = ImGui.GetColorU32(new Vector4(0.33f, 0.28f, 0.15f, 0.42f));
        var marker = ImGui.GetColorU32(new Vector4(0.82f, 0.21f, 0.29f, 1f));
        var labelColor = ImGui.GetColorU32(new Vector4(0.92f, 0.90f, 0.84f, 0.94f));

        drawList.AddRectFilled(origin, bottomRight, panelFill, 10f);
        drawList.AddRect(origin, bottomRight, border, 10f, ImDrawFlags.None, 2f);

        var previewMin = origin + new Vector2(14f, 14f);
        var previewMax = bottomRight - new Vector2(14f, 14f);
        var left = previewMin.X;
        var right = previewMax.X;
        var top = previewMin.Y;
        var bottom = previewMax.Y;

        var hasMap = this.TryBuildMapLink(fate, out var mapId, out var mapCoordinates, out _);
        var imageMin = previewMin;
        var imageMax = previewMax;
        var drewRealMap = hasMap
            && this.TryDrawGameMapBackground(fate.TerritoryTypeRowId, mapId, drawList, previewMin, previewMax, out imageMin, out imageMax);

        if (drewRealMap)
        {
            left = imageMin.X;
            right = imageMax.X;
            top = imageMin.Y;
            bottom = imageMax.Y;
            drawList.AddRectFilled(imageMin, imageMax, ImGui.GetColorU32(new Vector4(0.04f, 0.06f, 0.08f, 0.12f)));
            drawList.AddRect(imageMin, imageMax, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.16f)), 6f);
        }
        else
        {
            drawList.AddRectFilled(previewMin, previewMax, fill, 8f);

            for (var i = 1; i < 5; i++)
            {
                var x = left + ((right - left) / 5f) * i;
                var y = top + ((bottom - top) / 5f) * i;
                drawList.AddLine(new Vector2(x, top), new Vector2(x, bottom), grid, 1f);
                drawList.AddLine(new Vector2(left, y), new Vector2(right, y), grid, 1f);
            }
        }

        var mapRow = hasMap ? this.dataManager.GetExcelSheet<Map>()?.GetRowOrDefault(mapId) : null;
        var fateUv = mapRow is { } projection
            ? ZoneMapProjection.WorldToUv(fate.Position, projection.SizeFactor, projection.OffsetX, projection.OffsetY)
            : new Vector2(.5f);
        var normalizedX = Math.Clamp(fateUv.X, 0f, 1f);
        var normalizedY = Math.Clamp(fateUv.Y, 0f, 1f);
        var markerPos = new Vector2(
            left + ((right - left) * normalizedX),
            top + ((bottom - top) * normalizedY));

        // Draw Player Marker if available
        if (this.objectTable.LocalPlayer is { } localPlayer && fate.TerritoryTypeRowId == this.clientState.TerritoryType && mapRow is { } playerProjection)
        {
            var playerHasMap = this.Sightings.TryBuildMapLink(this.clientState.TerritoryType, localPlayer.Position, out var playerMapId, out _, out _);
            if (playerHasMap && playerMapId == mapId)
            {
                var playerUv = ZoneMapProjection.WorldToUv(localPlayer.Position, playerProjection.SizeFactor, playerProjection.OffsetX, playerProjection.OffsetY);
                var normPX = Math.Clamp(playerUv.X, 0f, 1f);
                var normPY = Math.Clamp(playerUv.Y, 0f, 1f);
                var pPos = new Vector2(left + ((right - left) * normPX), top + ((bottom - top) * normPY));
                drawList.AddCircleFilled(pPos, 4f, ImGui.GetColorU32(new Vector4(0.40f, 0.60f, 0.95f, 1f)));
                drawList.AddCircle(pPos, 6f, ImGui.GetColorU32(new Vector4(0.9f, 0.9f, 1f, 0.8f)), 0, 1.5f);
            }
        }

        // Draw FATE Completion Arc
        var progressRadius = 14f;
        var startAngle = -MathF.PI / 2f;
        var endAngle = startAngle + (fate.ProgressRatio * MathF.PI * 2f);
        drawList.PathArcTo(markerPos, progressRadius, startAngle, endAngle);
        drawList.PathStroke(ImGui.GetColorU32(new Vector4(0.97f, 0.87f, 0.63f, 0.95f)), ImDrawFlags.None, 3f);

        drawList.AddCircleFilled(markerPos, 7f, marker);
        drawList.AddCircle(markerPos, 11f, ImGui.GetColorU32(new Vector4(0.97f, 0.87f, 0.63f, 0.95f)), 0, 2f);
        drawList.AddText(new Vector2(previewMin.X, previewMin.Y - 4f), labelColor, drewRealMap ? "Game map" : "Field sketch");
        drawList.AddText(new Vector2(previewMin.X, previewMax.Y - 18f), labelColor, fate.ZoneName);

        ImGui.Dummy(size);
        EndCollapsiblePanel();
    }

    private bool TryDrawGameMapBackground(uint territoryTypeRowId, uint mapId, ImDrawListPtr drawList, Vector2 previewMin, Vector2 previewMax, out Vector2 imageMin, out Vector2 imageMax)
    {
        imageMin = previewMin;
        imageMax = previewMax;

        if (!this.TryGetGameMapTextureWrap(territoryTypeRowId, mapId, out var textureWrap))
        {
            return false;
        }

        var previewSize = previewMax - previewMin;
        if (previewSize.X <= 1f || previewSize.Y <= 1f)
        {
            return false;
        }

        var textureWidth = MathF.Max(1f, textureWrap.Width);
        var textureHeight = MathF.Max(1f, textureWrap.Height);
        var scale = MathF.Min(previewSize.X / textureWidth, previewSize.Y / textureHeight);
        if (scale <= 0f || float.IsNaN(scale) || float.IsInfinity(scale))
        {
            return false;
        }

        var imageSize = new Vector2(textureWidth * scale, textureHeight * scale);
        imageMin = previewMin + ((previewSize - imageSize) * 0.5f);
        imageMax = imageMin + imageSize;

        drawList.AddRectFilled(previewMin, previewMax, ImGui.GetColorU32(new Vector4(0.10f, 0.11f, 0.13f, 0.96f)), 8f);
        drawList.AddImage(textureWrap.Handle, imageMin, imageMax, Vector2.Zero, Vector2.One);
        return true;
    }

    private bool TryGetGameMapTextureWrap(uint territoryTypeRowId, uint mapId, out IDalamudTextureWrap textureWrap)
    {
        textureWrap = default!;

        if (!this.TryGetGameMapTexturePath(territoryTypeRowId, mapId, out var texturePath))
        {
            return false;
        }

        if (!this.mapPreviewTextureCache.TryGetValue(mapId, out var cachedEntry)
            || !string.Equals(cachedEntry.Path, texturePath, StringComparison.Ordinal))
        {
            cachedEntry = new MapPreviewTextureCacheEntry(texturePath, this.textureProvider.GetFromGame(texturePath));
            this.mapPreviewTextureCache[mapId] = cachedEntry;
        }

        if (!cachedEntry.Texture.TryGetWrap(out var resolvedTextureWrap, out _) || resolvedTextureWrap is null)
        {
            return false;
        }

        textureWrap = resolvedTextureWrap;
        return true;
    }

    private bool TryGetGameMapTexturePath(uint territoryTypeRowId, uint mapId, out string texturePath)
    {
        // Resolve the actual SqPack map asset first. Agent paths can refer to a
        // different layer or an unavailable background while the game map is shut.
        var map = this.dataManager.GetExcelSheet<Map>()!.GetRow(mapId);
        var id = map.Id.ToString();
        var path = $"ui/map/{id}/{id.Replace("/", "")}_m.tex";
        if (!string.IsNullOrWhiteSpace(id) && this.dataManager.FileExists(path))
        { texturePath = path; return true; }
        if (this.TryGetAgentMapTexturePath(territoryTypeRowId, mapId, out var agentPath)
            && this.dataManager.FileExists(agentPath))
        { texturePath = agentPath; return true; }
        texturePath = string.Empty;
        return false;
    }

    private unsafe bool TryGetAgentMapTexturePath(uint territoryTypeRowId, uint mapId, out string texturePath)
    {
        texturePath = string.Empty;

        var agentMap = AgentMap.Instance();
        if (agentMap is null)
        {
            return false;
        }

        if (agentMap->CurrentMapId == mapId && agentMap->CurrentTerritoryId == territoryTypeRowId)
        {
            texturePath = agentMap->CurrentMapBgPath.ToString()?.Trim() ?? string.Empty;
        }
        else if (agentMap->SelectedMapId == mapId && agentMap->SelectedTerritoryId == territoryTypeRowId)
        {
            texturePath = agentMap->SelectedMapBgPath.ToString()?.Trim() ?? string.Empty;
        }

        return !string.IsNullOrWhiteSpace(texturePath);
    }

    private string contentSearchQuery = string.Empty;
}
