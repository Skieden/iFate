using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Utility;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using iFate.Content;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private static readonly string[] RelicBookPromptTokens =
    [
        "trial", "braves", "book", "books", "poetics", "interested", "exchange", "purchase", "obtain", "animus", "dispose", "discard"
    ];

    private static readonly string[] RelicBookNegativePromptTokens =
    [
        "repair", "sell", "leave", "retainer", "materia", "meld"
    ];

    private static readonly string[] RelicBookNegativeChoiceTokens =
    [
        "back", "cancel", "later", "leave", "no", "not now", "nothing", "quit", "repair", "sell"
    ];

    private static readonly string[] RelicBookPurchaseChoiceTokens =
    [
        "exchange", "obtain", "purchase", "proceed", "yes"
    ];

    private static readonly string[] RelicBookDisposeChoiceTokens =
    [
        "dispose", "discard", "remove", "delete"
    ];

    private const string RelicBookVendorName = "G'jusana";
    private const double RelicBookInteractionTimeoutSeconds = 180d;
    private const double RelicBookStatusIntervalSeconds = 5d;
    private const double RelicNotebookAutoSyncIntervalSeconds = 1d;

    private RelicBookInteractionState? activeRelicBookInteraction;
    private DateTime lastAnimusNotebookAutoSyncUtc = DateTime.MinValue;

    private void DrawAnimusBookPlanner()
    {
        var books = AnimusBookCatalog.AllBooks()
            .OrderBy(book => book.SortOrder)
            .ToList();
        var explicitlySelectedBook = this.GetExplicitlySelectedAnimusBook();
        var selectedBook = explicitlySelectedBook ?? books.FirstOrDefault();
        var liveRelicNoteAvailable = this.HasLiveRelicNoteData();
        var notebookOpen = this.IsRelicNotebookOpen();

        this.TryAutoSyncSelectedAnimusBook(ref explicitlySelectedBook, ref selectedBook, liveRelicNoteAvailable, notebookOpen);

        if (!this.BeginCollapsiblePanel("iFateAnimusBooks", "ARR Animus books", new Vector2(0f, this.configuration.CompactWindow ? 380f : 440f)))
        {
            return;
        }

        ImGui.TextWrapped("Trials of the Braves now has a dedicated planner: pick the book you are working on, use the objective ledger to track progress, and optionally arm G'jusana dialog automation so iFate handles the book-selection menu instead of relying on the old FATE-only prompt path. iFate also scans inventory and key items for a currently held Animus book and can use that to seed the selected planner book.");
        ImGui.Spacing();

        var enableRelicDialogs = this.configuration.EnableRelicBookDialogAutomation;
        if (ImGui.Checkbox("Enable relic-book dialog automation", ref enableRelicDialogs))
        {
            this.configuration.EnableRelicBookDialogAutomation = enableRelicDialogs;
            this.configuration.Save();
        }

        var preferSelectedBookFates = this.configuration.PreferSelectedAnimusBookFates;
        if (ImGui.Checkbox("Prefer selected-book FATEs during continuous farming", ref preferSelectedBookFates))
        {
            this.configuration.PreferSelectedAnimusBookFates = preferSelectedBookFates;
            this.configuration.Save();
        }

        if (this.activeRelicBookInteraction is { } interaction)
        {
            ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), this.BuildRelicBookInteractionSummary(interaction));
            if (ImGui.SmallButton("Clear armed relic action"))
            {
                this.ClearActiveRelicBookInteraction("Cleared the armed relic-book interaction.");
            }
        }
        else
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No relic-book interaction is currently armed.");
        }

        if (liveRelicNoteAvailable)
        {
            ImGui.TextColored(new Vector4(0.44f, 0.86f, 0.58f, 1f), "Live relic-note data detected. Planner progress can sync from your active book without opening the notebook window.");
        }
        else if (notebookOpen)
        {
            ImGui.TextColored(new Vector4(0.44f, 0.86f, 0.58f, 1f), "Open relic notebook detected. Planner progress can sync from the in-game objective window.");
        }
        else
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Hold an active book to sync live progress automatically, or open the in-game relic notebook as a fallback import source.");
        }

        if (ImGui.SmallButton("Sync current book"))
        {
            if (!this.TrySyncAnimusBookProgress(showFeedback: true, out var syncedBook, out var syncMessage))
            {
                this.SetRouteActionStatus(syncMessage, new Vector4(0.98f, 0.45f, 0.38f, 1f));
            }
            else if (explicitlySelectedBook is null || !string.Equals(explicitlySelectedBook.BookKey, syncedBook.BookKey, StringComparison.OrdinalIgnoreCase))
            {
                explicitlySelectedBook = syncedBook;
                selectedBook = syncedBook;
            }
        }

        var detectedActiveBooks = this.GetDetectedActiveAnimusBooks();
        if (detectedActiveBooks.Count == 1)
        {
            var detectedBook = detectedActiveBooks[0];
            ImGui.TextColored(new Vector4(0.44f, 0.86f, 0.58f, 1f), $"Detected active book: {detectedBook.Book.Title} via {detectedBook.SourceLabel}.");
            if (explicitlySelectedBook is null || !string.Equals(explicitlySelectedBook.BookKey, detectedBook.Book.BookKey, StringComparison.OrdinalIgnoreCase))
            {
                if (ImGui.SmallButton("Use detected active book"))
                {
                    this.SetSelectedAnimusBook(detectedBook.Book.BookKey);
                    explicitlySelectedBook = detectedBook.Book;
                    selectedBook = detectedBook.Book;
                }
            }
        }
        else if (detectedActiveBooks.Count > 1)
        {
            var detectedSummary = string.Join(", ", detectedActiveBooks.Select(book => book.Book.Title));
            ImGui.TextColored(new Vector4(0.98f, 0.45f, 0.38f, 1f), $"Detected multiple Animus books in inventory: {detectedSummary}. Select the active one manually.");
        }
        else
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No active Animus book was detected in inventory or key items.");
        }

        ImGui.Spacing();
        if (ImGui.BeginCombo("Selected book", explicitlySelectedBook?.Title ?? "Select an Animus book"))
        {
            foreach (var book in books)
            {
                var isSelected = selectedBook is not null && string.Equals(book.BookKey, selectedBook.BookKey, StringComparison.OrdinalIgnoreCase);
                var unlockSuffix = this.IsAnimusBookUnlocked(book)
                    ? string.Empty
                    : $" (needs {this.GetAnimusBookUnlockLabel(book)})";

                if (ImGui.Selectable(book.Title + unlockSuffix, isSelected))
                {
                    this.SetSelectedAnimusBook(book.BookKey);
                    explicitlySelectedBook = book;
                    selectedBook = book;
                }

                if (isSelected)
                {
                    ImGui.SetItemDefaultFocus();
                }
            }

            ImGui.EndCombo();
        }

        if (explicitlySelectedBook is null && selectedBook is not null)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"No book is explicitly selected yet. The planner is previewing {selectedBook.Title} until you choose one or arm an action.");
        }

        if (selectedBook is null)
        {
            EndCollapsiblePanel();
            return;
        }

        var progress = this.GetAnimusBookProgress(selectedBook);
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), selectedBook.FamilyMenuLabel);
        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            this.IsAnimusBookUnlocked(selectedBook)
                ? (selectedBook.InitiallyAvailable ? "Available from the first G'jusana exchange list." : "Unlocked by the previous book in this family.")
                : $"Currently locked until {this.GetAnimusBookUnlockLabel(selectedBook)} is fully complete in the planner.");
        ImGui.ProgressBar(progress.Ratio, new Vector2(-1f, 0f), $"{progress.CurrentTotal}/{progress.TargetTotal}");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{progress.CompletedObjectives}/{progress.TotalObjectives} objective(s) complete.");
        ImGui.Spacing();

        if (ImGui.SmallButton("Arm G'jusana purchase"))
        {
            this.ArmRelicBookPurchase(selectedBook);
        }

        ImGui.SameLine();
        if (ImGui.SmallButton("Arm disposal"))
        {
            this.ArmRelicBookDisposal(selectedBook);
        }

        ImGui.SameLine();
        if (ImGui.SmallButton("Reset selected book progress"))
        {
            this.ResetAnimusBookProgress(selectedBook);
        }

        var liveSelectedBookFate = this.FindNextLiveSelectedAnimusBookFateCandidate(DateTime.UtcNow);
        if (liveSelectedBookFate is not null)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Route live book FATE"))
            {
                this.SetSelectedAnimusBook(selectedBook.BookKey);
                this.SelectTrackedFate(liveSelectedBookFate, ActivityJournalOrigin.Manual, "Relic planner", "Tracked selected Animus FATE from planner");
                this.StartRouteToFate(liveSelectedBookFate);
            }
        }

        ImGui.Spacing();
        foreach (var kind in new[] { AnimusObjectiveKind.Enemy, AnimusObjectiveKind.Dungeon, AnimusObjectiveKind.Fate, AnimusObjectiveKind.Leve })
        {
            var objectives = selectedBook.Objectives.Where(objective => objective.Kind == kind).ToList();
            if (objectives.Count == 0)
            {
                continue;
            }

            var completedCount = objectives.Count(objective => this.GetAnimusObjectiveCurrent(objective) >= objective.TargetCount);
            if (!ImGui.CollapsingHeader($"{this.GetAnimusObjectiveKindLabel(kind)} ({completedCount}/{objectives.Count})##{selectedBook.BookKey}-{kind}"))
            {
                continue;
            }

            foreach (var objective in objectives)
            {
                var current = this.GetAnimusObjectiveCurrent(objective);
                var complete = current >= objective.TargetCount;
                var liveObjectiveFate = objective.Kind == AnimusObjectiveKind.Fate
                    ? this.FindLiveAnimusFateCandidate(objective)
                    : null;
                ImGui.PushID(objective.ProgressKey);
                ImGui.TextColored(complete ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.84f, 0.76f, 0.50f, 1f), objective.Title);
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{this.GetAnimusObjectiveKindLabel(objective.Kind)} | {objective.ZoneName} | {current}/{objective.TargetCount} {objective.UnitLabel}");
                ImGui.TextWrapped(objective.Detail);

                if (ImGui.SmallButton("-"))
                {
                    this.AdjustAnimusObjectiveProgress(selectedBook, objective, -1);
                }

                ImGui.SameLine();
                if (ImGui.SmallButton("+"))
                {
                    this.AdjustAnimusObjectiveProgress(selectedBook, objective, 1);
                }

                ImGui.SameLine();
                if (ImGui.SmallButton("Done"))
                {
                    this.SetAnimusObjectiveProgress(selectedBook, objective, objective.TargetCount);
                }

                if (objective.Kind == AnimusObjectiveKind.Fate)
                {
                    if (liveObjectiveFate is not null)
                    {
                        ImGui.SameLine();
                        if (ImGui.SmallButton("Track live"))
                        {
                            this.SetSelectedAnimusBook(selectedBook.BookKey);
                            this.SelectTrackedFate(liveObjectiveFate, ActivityJournalOrigin.Manual, "Relic planner", "Tracked Animus objective FATE from planner");
                        }

                        ImGui.SameLine();
                        if (ImGui.SmallButton("Route live"))
                        {
                            this.SetSelectedAnimusBook(selectedBook.BookKey);
                            this.SelectTrackedFate(liveObjectiveFate, ActivityJournalOrigin.Manual, "Relic planner", "Tracked Animus objective FATE from planner");
                            this.StartRouteToFate(liveObjectiveFate);
                        }

                        ImGui.TextColored(new Vector4(0.44f, 0.86f, 0.58f, 1f), $"Live now: {liveObjectiveFate.Name} in {liveObjectiveFate.ZoneName} ({liveObjectiveFate.Distance:0}y)");
                    }
                    else if (!complete)
                    {
                        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No live match for this FATE objective is currently visible.");
                    }
                }

                ImGui.Spacing();
                ImGui.PopID();
            }
        }

        EndCollapsiblePanel();
    }

    private void TryAutoSyncSelectedAnimusBook(ref AnimusBookDefinition? explicitlySelectedBook, ref AnimusBookDefinition? selectedBook, bool liveRelicNoteAvailable, bool notebookOpen)
    {
        if ((!liveRelicNoteAvailable && !notebookOpen)
            || (DateTime.UtcNow - this.lastAnimusNotebookAutoSyncUtc).TotalSeconds < RelicNotebookAutoSyncIntervalSeconds)
        {
            return;
        }

        this.lastAnimusNotebookAutoSyncUtc = DateTime.UtcNow;
        if (this.TrySyncAnimusBookProgress(showFeedback: false, out var syncedBook, out _))
        {
            explicitlySelectedBook ??= syncedBook;
            selectedBook = syncedBook;
        }
    }

    private void DrawAnimusAutomationControlPanel(bool compact)
    {
        var panelOpen = compact
            ? ImGui.CollapsingHeader("Animus automation##iFateAnimusAutomationPanel", ImGuiTreeNodeFlags.DefaultOpen | ImGuiTreeNodeFlags.SpanAvailWidth)
            : this.BeginCollapsiblePanel("iFateAnimusAutomationPanel", "Animus automation control panel", new Vector2(0f, this.configuration.CompactWindow ? 340f : 400f));
        if (!panelOpen)
        {
            return;
        }

        this.DrawAnimusAutomationControlPanelBody(compact, standaloneWindow: false);

        if (!compact)
        {
            EndCollapsiblePanel();
        }
    }

    private void DrawAnimusAutomationStandaloneControlPanel()
        => this.DrawAnimusAutomationControlPanelBody(compact: true, standaloneWindow: true);

    private void DrawAnimusAutomationControlPanelBody(bool compact, bool standaloneWindow)
    {
        this.SyncInventoryProgress();

        var books = AnimusBookCatalog.AllBooks()
            .OrderBy(book => book.SortOrder)
            .ToList();
        var explicitlySelectedBook = this.GetExplicitlySelectedAnimusBook();
        var selectedBook = explicitlySelectedBook ?? books.FirstOrDefault();
        var liveRelicNoteAvailable = this.HasLiveRelicNoteData();
        var notebookOpen = this.IsRelicNotebookOpen();
        this.TryAutoSyncSelectedAnimusBook(ref explicitlySelectedBook, ref selectedBook, liveRelicNoteAvailable, notebookOpen);

        if (selectedBook is null)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No Animus books are available.");
            return;
        }

        var detectedActiveBooks = this.GetDetectedActiveAnimusBooks();
        var pendingFateCredits = this.BuildPendingSelectedAnimusFateCredits();
        var pendingFateCreditsByObjective = pendingFateCredits
            .GroupBy(credit => credit.Objective.ProgressKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Sum(credit => credit.Count), StringComparer.OrdinalIgnoreCase);
        var pendingFateCreditCount = pendingFateCredits.Sum(credit => credit.Count);

        ImGui.TextWrapped(standaloneWindow
            ? "Standalone book automation: pick an Animus book, sync its live note state, and drive each unfinished section from one focused panel."
            : compact
                ? "Book-specific automation: sync note state, jump to task zones, and route live book FATEs."
                : "This control panel turns the selected Animus book into concrete actions: sync live note state, arm G'jusana menus, jump to task zones, and hand unfinished book FATEs to the routing stack.");
        ImGui.Spacing();

        if (ImGui.BeginCombo($"Selected book##AnimusAutomationSelectedBook::{(standaloneWindow ? "Window" : (compact ? "Compact" : "Full"))}", explicitlySelectedBook?.Title ?? selectedBook.Title))
        {
            foreach (var book in books)
            {
                var isSelected = string.Equals(book.BookKey, selectedBook.BookKey, StringComparison.OrdinalIgnoreCase);
                var unlockSuffix = this.IsAnimusBookUnlocked(book)
                    ? string.Empty
                    : $" (needs {this.GetAnimusBookUnlockLabel(book)})";

                if (ImGui.Selectable(book.Title + unlockSuffix, isSelected))
                {
                    this.SetSelectedAnimusBook(book.BookKey);
                    explicitlySelectedBook = book;
                    selectedBook = book;
                }

                if (isSelected)
                {
                    ImGui.SetItemDefaultFocus();
                }
            }

            ImGui.EndCombo();
        }

        var bookProgress = this.GetAnimusBookProgress(selectedBook);
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), selectedBook.Title);
        ImGui.SameLine(0f, 8f);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), selectedBook.FamilyMenuLabel);
        ImGui.ProgressBar(bookProgress.Ratio, new Vector2(-1f, 0f), $"{bookProgress.CurrentTotal}/{bookProgress.TargetTotal}");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{bookProgress.CompletedObjectives}/{bookProgress.TotalObjectives} objective(s) complete.");

        if (explicitlySelectedBook is null)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Planner selection is implicit; {selectedBook.Title} is being previewed until you pick or detect a book.");
        }

        if (detectedActiveBooks.Count == 1)
        {
            var detectedBook = detectedActiveBooks[0];
            var detectedMatchesSelected = string.Equals(detectedBook.Book.BookKey, selectedBook.BookKey, StringComparison.OrdinalIgnoreCase);
            ImGui.TextColored(
                detectedMatchesSelected ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.84f, 0.76f, 0.50f, 1f),
                detectedMatchesSelected
                    ? $"Active book detected via {detectedBook.SourceLabel}."
                    : $"Detected active book: {detectedBook.Book.Title} via {detectedBook.SourceLabel}.");

            if (!detectedMatchesSelected && ImGui.SmallButton($"Use detected##AnimusAutomationUseDetected::{selectedBook.BookKey}::{(standaloneWindow ? "Window" : (compact ? "Compact" : "Full"))}"))
            {
                this.SetSelectedAnimusBook(detectedBook.Book.BookKey);
                explicitlySelectedBook = detectedBook.Book;
                selectedBook = detectedBook.Book;
                bookProgress = this.GetAnimusBookProgress(selectedBook);
            }
        }
        else if (detectedActiveBooks.Count > 1)
        {
            var detectedSummary = string.Join(", ", detectedActiveBooks.Select(book => book.Book.Title));
            ImGui.TextColored(new Vector4(0.98f, 0.45f, 0.38f, 1f), $"Multiple books are detected: {detectedSummary}. Pick one before arming automation.");
        }

        if (liveRelicNoteAvailable)
        {
            ImGui.TextColored(new Vector4(0.44f, 0.86f, 0.58f, 1f), "Live relic-note data is available; sync can import the active book without opening the notebook UI.");
        }
        else if (notebookOpen)
        {
            ImGui.TextColored(new Vector4(0.44f, 0.86f, 0.58f, 1f), "The relic notebook is open; sync can fall back to the notebook window.");
        }
        else
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Hold an active book or open the notebook window to let sync import finished tasks.");
        }

        if (this.activeRelicBookInteraction is { } interaction)
        {
            ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), this.BuildRelicBookInteractionSummary(interaction));
        }

        if (pendingFateCredits.Count > 0)
        {
            ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), $"{pendingFateCreditCount} ready selected-book FATE credit(s) are waiting across {pendingFateCredits.Count} unfinished objective(s).");
        }
        else
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No selected-book FATE credit is waiting in the completion inbox right now.");
        }

        if (ImGui.BeginTable($"iFateAnimusAutomationActions::{selectedBook.BookKey}::{(standaloneWindow ? "Window" : (compact ? "Compact" : "Full"))}", 5, ImGuiTableFlags.SizingStretchSame))
        {
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            if (ImGui.Button("Sync", new Vector2(-1f, 0f)))
            {
                this.SyncAnimusBookFromUi();
            }

            ImGui.TableNextColumn();
            if (ImGui.Button("Buy", new Vector2(-1f, 0f)))
            {
                this.ArmRelicBookPurchase(selectedBook);
            }

            ImGui.TableNextColumn();
            if (ImGui.Button("Drop", new Vector2(-1f, 0f)))
            {
                this.ArmRelicBookDisposal(selectedBook);
            }

            ImGui.TableNextColumn();
            if (ImGui.Button("Farm", new Vector2(-1f, 0f)))
            {
                this.ArmSelectedAnimusBookContinuousFarming(selectedBook);
            }

            ImGui.TableNextColumn();
            var hasBookAutomationArmed = this.activeRelicBookInteraction is not null
                || this.HasContinuousFateAutomationArmed()
                || this.HasAnimusEnemyBookAutomationArmed();
            ImGui.BeginDisabled(!hasBookAutomationArmed);
            if (ImGui.Button("Stop", new Vector2(-1f, 0f)))
            {
                if (this.activeRelicBookInteraction is not null)
                {
                    this.ClearActiveRelicBookInteraction("Cleared the armed relic-book interaction.");
                }

                if (this.HasContinuousFateAutomationArmed())
                {
                    this.StopContinuousFateAutomationFromUi();
                }

                if (this.HasAnimusEnemyBookAutomationArmed())
                {
                    this.StopAnimusEnemyBookAutomationFromUi();
                }
            }
            ImGui.EndDisabled();

            ImGui.EndTable();
        }

        // Full automation: Questionable integration (fully automated accept/complete/hand-in)
        ImGui.Spacing();
        if (ImGui.Button("Questionable: AutoRun Leves (FULL AUTO)", new Vector2(-1f, 0f)))
        {
            if (!this.configuration.EnableQuestionableAutomation)
            {
                this.SetRouteActionStatus("Enable Questionable automation in settings before running.", new Vector4(0.98f, 0.45f, 0.38f, 1f));
            }
            else
            {
                var ipc = new iFate.Services.QuestionableIpc(this.pluginInterface, this.activityJournal);
                var runner = new LeveRunner(ipc, new NavMovementIpcAdapter(this.movementIpc), this.activityJournal);
                var dryRun = this.configuration.QuestionableDryRunByDefault || this.configuration.QuestionableStepByStepMode;
                // run in background so UI thread is not blocked
                _ = Task.Run(async () =>
                {
                    try
                    {
                        this.SetRouteActionStatus("Questionable automation started.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
                        foreach (var book in books)
                        {
                                        if (this.configuration.QuestionableStepByStepMode)
                                        {
                                            // Enqueue books for interactive step-by-step confirmation in the UI
                                            lock (this.questionableStepQueue)
                                            {
                                                this.questionableStepQueue.Add(book);
                                            }
                                            this.showQuestionableStepModalRequested = true;
                                        }
                                        else
                                        {
                                            var res = await runner.RunBookAutoAsync(book, dryRun, TimeSpan.FromSeconds(60), CancellationToken.None);
                                            this.pluginLog?.Information("Questionable AutoRun: book={BookKey}, result={Result}", book.BookKey, res);
                                            this.activityJournal.Record(ActivityJournalOrigin.Automated, "Questionable", "AutoRun book", book.BookKey, book.Title);
                                            this.SetRouteActionStatus($"Questionable: processed {book.Title} => {res}", new Vector4(0.44f, 0.86f, 0.58f, 1f));
                                        }
                        }

                        this.SetRouteActionStatus("Questionable automation finished.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
                    }
                    catch (Exception ex)
                    {
                        this.pluginLog?.Error(ex, "Questionable automation encountered an error");
                        this.SetRouteActionStatus("Questionable automation failed (see log).", new Vector4(0.98f, 0.45f, 0.38f, 1f));
                    }
                });
            }
        }

        ImGui.Spacing();
        if (ImGui.Button("Questionable: Update DLLs & Probe", new Vector2(-1f, 0f)))
        {
            try
            {
                var updater = new iFate.Services.QuestionableUpdater(Environment.CurrentDirectory);
                var outPath = updater.UpdateFromInstalledPlugin();
                if (string.IsNullOrEmpty(outPath))
                {
                    this.SetRouteActionStatus("Questionable: update/probe failed or no installed plugin found.", new Vector4(0.98f, 0.45f, 0.38f, 1f));
                }
                else
                {
                    this.SetRouteActionStatus($"Questionable probe written: {outPath}", new Vector4(0.44f, 0.86f, 0.58f, 1f));
                    this.pluginLog?.Information("Questionable updater wrote probe: {Path}", outPath);
                }
            }
            catch (Exception ex)
            {
                this.SetRouteActionStatus("Questionable: update/probe failed (see log)", new Vector4(0.98f, 0.45f, 0.38f, 1f));
                this.pluginLog?.Error(ex, "Questionable updater failed");
            }
        }

        // existing probe-only button preserved below
        if (ImGui.Button("Questionable: Probe IPCs (detect-only)", new Vector2(-1f, 0f)))
        {
            var ipc = new iFate.Services.QuestionableIpc(this.pluginInterface, this.activityJournal);
            try
            {
                // Write a detailed JSON probe to the plugin config directory and return the path
                var outPath = ipc.DumpProbeResultsToFile();
                // Also produce a short summary for immediate feedback
                var details = ipc.ProbeAvailableIpcsDetailed().ToList();
                if (details.Count == 0)
                {
                    this.SetRouteActionStatus($"Questionable: no IPC candidates detected. Probe written: {outPath}", new Vector4(0.98f, 0.45f, 0.38f, 1f));
                }
                else
                {
                    var summary = string.Join(", ", details.Select(d => $"{d.Name} (action={d.HasAction}, func={d.HasFunction})"));
                    this.SetRouteActionStatus($"Questionable IPCs: {summary} — probe: {outPath}", new Vector4(0.44f, 0.86f, 0.58f, 1f));
                    this.pluginLog?.Information("Questionable probe: {Summary}; file={Path}", summary, outPath);
                }
            }
            catch (Exception ex)
            {
                this.SetRouteActionStatus("Questionable: probe failed (see log)", new Vector4(0.98f, 0.45f, 0.38f, 1f));
                this.pluginLog?.Error(ex, "Questionable probe failed");
            }
        }

        // Draw step-by-step confirmation modal if requested
        if (this.showQuestionableStepModalRequested)
        {
            ImGui.OpenPopup("QuestionableStepConfirm");
            this.showQuestionableStepModalRequested = false;
            lock (this.questionableStepQueue)
            {
                if (this.questionableStepQueue.Count > 0 && this.currentQuestionableStepBook is null)
                {
                    this.currentQuestionableStepBook = this.questionableStepQueue[0];
                }
            }
        }

        if (ImGui.BeginPopupModal("QuestionableStepConfirm", ImGuiWindowFlags.AlwaysAutoResize))
        {
            var book = this.currentQuestionableStepBook;
            if (book is null)
            {
                ImGui.Text("No book queued.");
                if (ImGui.Button("Close"))
                {
                    ImGui.CloseCurrentPopup();
                    this.currentQuestionableStepBook = null;
                }
                ImGui.EndPopup();
            }
            else
            {
                ImGui.TextWrapped($"Run automation for '{book.Title}'? (Confirm runs one book at a time)");
                ImGui.Spacing();
                if (ImGui.Button("Confirm"))
                {
                    ImGui.CloseCurrentPopup();
                    var runBook = book;
                    this.currentQuestionableStepBook = null;
                    // dequeue
                    lock (this.questionableStepQueue)
                    {
                        if (this.questionableStepQueue.Count > 0)
                        {
                            this.questionableStepQueue.RemoveAt(0);
                        }
                    }

                    // run in background
                    _ = Task.Run(async () =>
                    {
                        var ipc = new iFate.Services.QuestionableIpc(this.pluginInterface, this.activityJournal);
                        var runner = new LeveRunner(ipc, new NavMovementIpcAdapter(this.movementIpc), this.activityJournal);
                        this.activityJournal.Record(ActivityJournalOrigin.Automated, "Questionable", "StartBook", runBook.BookKey, runBook.Title);
                        var res = await runner.RunBookAutoAsync(runBook, dryRun: false, TimeSpan.FromSeconds(60), CancellationToken.None);
                        this.activityJournal.Record(ActivityJournalOrigin.Automated, "Questionable", $"FinishBook: {res}", runBook.BookKey, runBook.Title);
                        this.pluginLog?.Information("Questionable step-run: book={BookKey}, result={Result}", runBook.BookKey, res);
                        // if more books queued, prepare next
                        lock (this.questionableStepQueue)
                        {
                            if (this.questionableStepQueue.Count > 0)
                            {
                                this.currentQuestionableStepBook = this.questionableStepQueue[0];
                                this.showQuestionableStepModalRequested = true;
                            }
                        }
                    });
                }
                ImGui.SameLine();
                if (ImGui.Button("Skip"))
                {
                    ImGui.CloseCurrentPopup();
                    // remove head
                    lock (this.questionableStepQueue)
                    {
                        if (this.questionableStepQueue.Count > 0)
                        {
                            this.questionableStepQueue.RemoveAt(0);
                        }
                        this.currentQuestionableStepBook = this.questionableStepQueue.Count > 0 ? this.questionableStepQueue[0] : null;
                        if (this.currentQuestionableStepBook is not null)
                            this.showQuestionableStepModalRequested = true;
                    }
                }
                ImGui.SameLine();
                if (ImGui.Button("Cancel All"))
                {
                    ImGui.CloseCurrentPopup();
                    lock (this.questionableStepQueue)
                    {
                        this.questionableStepQueue.Clear();
                    }
                    this.currentQuestionableStepBook = null;
                }

                ImGui.EndPopup();
            }
        }

        var preferSelectedBookFates = this.configuration.PreferSelectedAnimusBookFates;
        if (ImGui.Checkbox($"Prefer selected-book FATEs##AnimusAutomationPreferSelected::{(standaloneWindow ? "Window" : (compact ? "Compact" : "Full"))}", ref preferSelectedBookFates))
        {
            this.configuration.PreferSelectedAnimusBookFates = preferSelectedBookFates;
            this.configuration.Save();
        }

        var continuousFateAutomation = this.configuration.EnableContinuousFateAutomation;
        if (ImGui.Checkbox($"Continuous FATE automation##AnimusAutomationContinuous::{(standaloneWindow ? "Window" : (compact ? "Compact" : "Full"))}", ref continuousFateAutomation))
        {
            this.SetContinuousFateAutomationEnabled(continuousFateAutomation, "Relic book automation");
        }

        ImGui.Spacing();
        foreach (var kind in new[] { AnimusObjectiveKind.Enemy, AnimusObjectiveKind.Dungeon, AnimusObjectiveKind.Fate, AnimusObjectiveKind.Leve })
        {
            this.DrawAnimusAutomationSection(selectedBook, kind, compact, pendingFateCreditsByObjective);
        }
    }

    private void DrawAnimusAutomationSection(AnimusBookDefinition selectedBook, AnimusObjectiveKind kind, bool compact, IReadOnlyDictionary<string, int> pendingFateCreditsByObjective)
    {
        var objectives = selectedBook.Objectives.Where(objective => objective.Kind == kind).ToList();
        if (objectives.Count == 0)
        {
            return;
        }

        var incompleteObjectives = objectives
            .Where(objective => this.GetAnimusObjectiveCurrent(objective) < objective.TargetCount)
            .ToList();
        var preserveBookOrder = kind == AnimusObjectiveKind.Enemy;
        var displayedObjectives = preserveBookOrder ? objectives : incompleteObjectives;
        var completedCount = objectives.Count - incompleteObjectives.Count;
        var flags = ImGuiTreeNodeFlags.SpanAvailWidth;
        if (compact || incompleteObjectives.Count <= 2)
        {
            flags |= ImGuiTreeNodeFlags.DefaultOpen;
        }

        if (!ImGui.CollapsingHeader($"{this.GetAnimusObjectiveKindLabel(kind)} automation ({completedCount}/{objectives.Count} complete)##{selectedBook.BookKey}-{kind}-automation", flags))
        {
            return;
        }

        ImGui.TextWrapped(this.BuildAnimusSectionAutomationTechnique(kind));

        if (ImGui.SmallButton($"Sync note##{selectedBook.BookKey}-{kind}-automation-sync"))
        {
            this.SyncAnimusBookFromUi();
        }

        if (kind == AnimusObjectiveKind.Fate)
        {
            var pendingObjectiveCredits = incompleteObjectives.Sum(objective => pendingFateCreditsByObjective.TryGetValue(objective.ProgressKey, out var pendingCreditCount) ? pendingCreditCount : 0);
            if (pendingObjectiveCredits > 0)
            {
                ImGui.SameLine();
                if (ImGui.SmallButton($"Apply ready inbox##{selectedBook.BookKey}-{kind}-automation-apply"))
                {
                    this.TriggerBulkApplyFromToolbar();
                }

                ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), $"{pendingObjectiveCredits} ready completion credit(s) are queued for unfinished book FATEs.");
            }
        }

        if (preserveBookOrder)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Showing the full monster order so this section matches the book even after some kills are complete.");
        }

        if (incompleteObjectives.Count == 0 && !preserveBookOrder)
        {
            ImGui.TextColored(new Vector4(0.44f, 0.86f, 0.58f, 1f), "This section is complete.");
            ImGui.Spacing();
            return;
        }

        if (preserveBookOrder)
        {
            const int cols = 3;
            if (ImGui.BeginTable($"AnimusEnemyGrid::{selectedBook.BookKey}", cols, ImGuiTableFlags.SizingStretchSame))
            {
                for (var i = 0; i < displayedObjectives.Count; i++)
                {
                    if (i % cols == 0)
                        ImGui.TableNextRow();

                    ImGui.TableSetColumnIndex(i % cols);
                    var objective = displayedObjectives[i];
                    ImGui.PushID($"AnimusAutomationGrid::{selectedBook.BookKey}::{objective.ProgressKey}");
                    ImGui.BeginGroup();
                    this.DrawAnimusObjectiveAutomationCard(selectedBook, objective, compact, pendingFateCreditsByObjective);
                    ImGui.EndGroup();
                    ImGui.PopID();
                }

                // Ensure table has consistent row height for remaining empty cells in final row
                var remainder = displayedObjectives.Count % cols;
                if (remainder != 0)
                {
                    for (var j = remainder; j < cols; j++)
                    {
                        ImGui.TableSetColumnIndex(j);
                        ImGui.Text("\n");
                    }
                }

                ImGui.EndTable();
            }
        }
        else
        {
            foreach (var objective in displayedObjectives)
            {
                this.DrawAnimusObjectiveAutomationRow(selectedBook, objective, compact, pendingFateCreditsByObjective);
            }
        }

        ImGui.Spacing();
    }

    private void DrawAnimusObjectiveAutomationRow(AnimusBookDefinition book, AnimusObjectiveDefinition objective, bool compact, IReadOnlyDictionary<string, int> pendingFateCreditsByObjective)
    {
        var current = this.GetAnimusObjectiveCurrent(objective);
        var objectiveComplete = current >= objective.TargetCount;
        var liveObjectiveFate = objective.Kind == AnimusObjectiveKind.Fate
            ? this.FindLiveAnimusFateCandidate(objective)
            : null;
        var pendingCreditCount = objective.Kind == AnimusObjectiveKind.Fate
            && pendingFateCreditsByObjective.TryGetValue(objective.ProgressKey, out var resolvedPendingCreditCount)
                ? resolvedPendingCreditCount
                : 0;
        var teleportHint = objective.Kind == AnimusObjectiveKind.Dungeon
            ? null
            : this.GetPreferredAetheryteHint(objective.ZoneName);

        ImGui.PushID($"AnimusAutomation::{book.BookKey}::{objective.ProgressKey}");
        ImGui.TextColored(
            objectiveComplete ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.84f, 0.76f, 0.50f, 1f),
            objective.Title);
        ImGui.SameLine(0f, 8f);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{current}/{objective.TargetCount} {objective.UnitLabel}");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), objective.ZoneName);
        ImGui.TextWrapped(this.BuildAnimusObjectiveAutomationTechnique(objective, liveObjectiveFate, pendingCreditCount, teleportHint is not null));
        if (!compact)
        {
            ImGui.TextWrapped(objective.Detail);
        }

        var renderedAction = false;
        if (teleportHint is not null)
        {
            if (ImGui.SmallButton("TP zone"))
            {
                this.SetSelectedAnimusBook(book.BookKey);
                this.TeleportToNearestAetheryte(teleportHint);
            }

            renderedAction = true;
        }

        if (objective.Kind == AnimusObjectiveKind.Enemy)
        {
            if (renderedAction)
            {
                ImGui.SameLine();
            }

            var canRouteAndKill = this.CanArmAnimusEnemyObjectiveAutomation(book, objective, out var routeAndKillDetail);
            ImGui.BeginDisabled(!canRouteAndKill);
            if (ImGui.SmallButton("Route + kill") && canRouteAndKill)
            {
                this.TryArmAnimusEnemyObjectiveAutomation(book, objective);
            }

            ImGui.EndDisabled();
            if (!canRouteAndKill && ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(routeAndKillDetail);
            }

            renderedAction = true;
        }

        if (objective.Kind == AnimusObjectiveKind.Fate)
        {
            if (liveObjectiveFate is not null)
            {
                if (renderedAction)
                {
                    ImGui.SameLine();
                }

                if (ImGui.SmallButton("Track live"))
                {
                    this.SetSelectedAnimusBook(book.BookKey);
                    this.SelectTrackedFate(liveObjectiveFate, ActivityJournalOrigin.Manual, "Relic automation", "Tracked Animus objective FATE from automation console");
                }

                ImGui.SameLine();
                if (ImGui.SmallButton("Route live"))
                {
                    this.SetSelectedAnimusBook(book.BookKey);
                    this.SelectTrackedFate(liveObjectiveFate, ActivityJournalOrigin.Manual, "Relic automation", "Tracked Animus objective FATE from automation console");
                    this.StartRouteToFate(liveObjectiveFate);
                }

                renderedAction = true;
            }

            if (pendingCreditCount > 0)
            {
                if (renderedAction)
                {
                    ImGui.SameLine();
                }

                if (ImGui.SmallButton("Apply inbox"))
                {
                    this.TriggerBulkApplyFromToolbar();
                }

                renderedAction = true;
            }
        }

        if (!renderedAction)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No direct one-click action exists for this task yet; clear it, then sync the live book state.");
        }

        if (objective.Kind == AnimusObjectiveKind.Fate)
        {
            if (liveObjectiveFate is not null)
            {
                ImGui.TextColored(new Vector4(0.44f, 0.86f, 0.58f, 1f), $"Live now: {liveObjectiveFate.Name} in {liveObjectiveFate.ZoneName} ({liveObjectiveFate.Distance:0}y)");
            }
            else if (pendingCreditCount > 0)
            {
                ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), $"{pendingCreditCount} ready completion credit(s) are queued for this objective.");
            }
        }
        else if (objective.Kind == AnimusObjectiveKind.Enemy
            && this.activeAnimusEnemyAutomation is not null
            && string.Equals(this.activeAnimusEnemyAutomation.ObjectiveProgressKey, objective.ProgressKey, StringComparison.OrdinalIgnoreCase))
        {
            ImGui.TextColored(new Vector4(0.52f, 0.82f, 0.95f, 1f), $"Active: sweeping {objective.Title} near {objective.ZoneName}.");
        }

        ImGui.Spacing();
        ImGui.PopID();
    }

    private void DrawAnimusObjectiveAutomationCard(AnimusBookDefinition book, AnimusObjectiveDefinition objective, bool compact, IReadOnlyDictionary<string, int> pendingFateCreditsByObjective)
    {
        var current = this.GetAnimusObjectiveCurrent(objective);
        var objectiveComplete = current >= objective.TargetCount;
        var pendingCreditCount = objective.Kind == AnimusObjectiveKind.Fate
            && pendingFateCreditsByObjective.TryGetValue(objective.ProgressKey, out var resolvedPendingCreditCount)
                ? resolvedPendingCreditCount
                : 0;

        // Compact card layout: title, count, zone, then a full-width action button where applicable.
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(6f, 6f));
        ImGui.BeginGroup();
        ImGui.TextColored(objectiveComplete ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.84f, 0.76f, 0.50f, 1f), objective.Title);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{current}/{objective.TargetCount}");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), objective.ZoneName);

        ImGui.Dummy(new Vector2(0f, 4f));

        // Use a wider button to improve clickability and visual parity with the in-game card.
        if (objective.Kind == AnimusObjectiveKind.Enemy)
        {
            var canRouteAndKill = this.CanArmAnimusEnemyObjectiveAutomation(book, objective, out var routeAndKillDetail);
            ImGui.BeginDisabled(!canRouteAndKill);
            if (ImGui.Button("Route + kill", new Vector2(-1f, 0f)) && canRouteAndKill)
            {
                this.TryArmAnimusEnemyObjectiveAutomation(book, objective);
            }
            ImGui.EndDisabled();
            if (!canRouteAndKill && ImGui.IsItemHovered())
                ImGui.SetTooltip(routeAndKillDetail);
        }
        else if (objective.Kind == AnimusObjectiveKind.Fate)
        {
            var liveObjectiveFate = this.FindLiveAnimusFateCandidate(objective);
            if (liveObjectiveFate is not null)
            {
                ImGui.BeginGroup();
                if (ImGui.Button("Track", new Vector2(80f, 0f)))
                {
                    this.SetSelectedAnimusBook(book.BookKey);
                    this.SelectTrackedFate(liveObjectiveFate, ActivityJournalOrigin.Manual, "Relic automation", "Tracked Animus objective FATE from automation console");
                }
                ImGui.SameLine();
                if (ImGui.Button("Route", new Vector2(80f, 0f)))
                {
                    this.SetSelectedAnimusBook(book.BookKey);
                    this.SelectTrackedFate(liveObjectiveFate, ActivityJournalOrigin.Manual, "Relic automation", "Tracked Animus objective FATE from automation console");
                    this.StartRouteToFate(liveObjectiveFate);
                }
                ImGui.EndGroup();
            }
            else if (pendingCreditCount > 0)
            {
                if (ImGui.Button($"Apply ({pendingCreditCount})", new Vector2(-1f, 0f)))
                {
                    this.TriggerBulkApplyFromToolbar();
                }
            }
        }

        ImGui.EndGroup();
        ImGui.PopStyleVar();
    }

    private string BuildAnimusSectionAutomationTechnique(AnimusObjectiveKind kind)
        => kind switch
        {
            AnimusObjectiveKind.Enemy => "Technique: route into the recorded spawn area, let iFate sweep nearby matching mobs with the internal combat runner, then keep syncing the live relic note until the kill counter caps out.",
            AnimusObjectiveKind.Dungeon => "Technique: dungeon entry is still manual, but the live relic note can import each cleared checkbox right after the duty ends.",
            AnimusObjectiveKind.Fate => "Technique: live FATE detection can track, route, or continuously farm only the unfinished selected-book FATEs, and the completion inbox can credit them when ready.",
            AnimusObjectiveKind.Leve => "Technique: jump straight to the issuing zone, run the leve, then sync the live relic note to flip the completion state.",
            _ => "Technique: complete the objective and sync the live book state.",
        };

    private string BuildAnimusObjectiveAutomationTechnique(AnimusObjectiveDefinition objective, FateViewModel? liveObjectiveFate, int pendingCreditCount, bool canTeleportToZone)
        => objective.Kind switch
        {
            AnimusObjectiveKind.Enemy => canTeleportToZone
                ? $"Technique: jump to {objective.ZoneName}, then use Route + kill so iFate can run to the recorded spawn anchor, acquire {objective.Title}, and sync the live kill count back from the relic note."
                : "Technique: use Route + kill to camp the recorded spawn area, clear matching mobs, and let live relic-note sync import the updated kill counter.",
            AnimusObjectiveKind.Dungeon => $"Technique: clear {objective.Title}, then use note sync to import the finished checkbox instead of marking it by hand.",
            AnimusObjectiveKind.Fate when liveObjectiveFate is not null => $"Technique: {liveObjectiveFate.Name} is live right now, so this objective can be tracked or routed immediately.",
            AnimusObjectiveKind.Fate when pendingCreditCount > 0 => $"Technique: the completion inbox already holds {pendingCreditCount} ready credit(s) for this FATE; apply the ready inbox to land them on the selected book.",
            AnimusObjectiveKind.Fate when canTeleportToZone => $"Technique: keep the book selected so continuous farming prefers this FATE when it appears, or jump to {objective.ZoneName} early to camp the spawn.",
            AnimusObjectiveKind.Fate => "Technique: keep the book selected so continuous farming and completion credit both stay pinned to this unfinished FATE.",
            AnimusObjectiveKind.Leve when canTeleportToZone => $"Technique: jump into {objective.ZoneName}, clear the leve, then sync the live relic note to import the checkbox.",
            AnimusObjectiveKind.Leve => "Technique: clear the leve, then sync the live relic note to import the checkbox.",
            _ => "Technique: complete the task and sync the live book state.",
        };

    private void SyncAnimusBookFromUi()
    {
        if (!this.TrySyncAnimusBookProgress(showFeedback: true, out _, out var syncMessage))
        {
            this.SetRouteActionStatus(syncMessage, new Vector4(0.98f, 0.45f, 0.38f, 1f));
        }
    }

    private void ArmSelectedAnimusBookContinuousFarming(AnimusBookDefinition book)
    {
        this.SetSelectedAnimusBook(book.BookKey);
        if (!this.configuration.PreferSelectedAnimusBookFates)
        {
            this.configuration.PreferSelectedAnimusBookFates = true;
            this.configuration.Save();
        }

        this.SetContinuousFateAutomationEnabled(true, "Relic book automation");
        this.SetRouteActionStatus($"Continuous FATE automation is prioritizing {book.Title}.", ContinuousFateArmedColor);
    }

    private IReadOnlyList<SelectedAnimusFateCredit> BuildPendingSelectedAnimusFateCredits()
    {
        var readyRecords = this.configuration.FateCompletions
            .Where(record => !record.Applied && this.IsReadyDetectedCompletion(record))
            .ToList();
        return this.BuildSelectedAnimusFateCreditPlan(readyRecords);
    }

    private void ProcessRelicBookAutomation()
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        var interaction = this.activeRelicBookInteraction;
        if (interaction is null
            || !this.configuration.EnableRelicBookDialogAutomation
            || this.activeFateInteraction is not null
            || this.activeAnimusEnemyAutomation is not null
            || this.activeRoute is not null
            || this.activeRouteTeleport is not null
            || this.activeArrival is not null
            || this.pendingPostFateMount is not null
            || this.IsAutomationSafetyLockoutActive())
        {
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null || !this.clientState.IsLoggedIn)
        {
            return;
        }

        var now = DateTime.UtcNow;
        if ((now - interaction.ArmedUtc).TotalSeconds >= RelicBookInteractionTimeoutSeconds)
        {
            this.ClearActiveRelicBookInteraction($"Timed out the armed relic-book interaction for {interaction.SelectedBookTitle}.");
            return;
        }

        if (this.TryHandleRelicBookYesNoPrompt(localPlayer.Position)
            || this.TryHandleRelicBookSelectStringPrompt(localPlayer.Position)
            || this.TryHandleRelicBookSelectIconStringPrompt(localPlayer.Position)
            || this.TryHandleRelicBookTalkPrompt(localPlayer.Position))
        {
            return;
        }

        if (this.TryOpenRelicBookInteraction(localPlayer.Position, interaction))
        {
            return;
        }

        if ((now - interaction.LastStatusUtc).TotalSeconds < RelicBookStatusIntervalSeconds)
        {
            return;
        }

        interaction.LastStatusUtc = now;
        this.SetRouteActionStatus(this.BuildRelicBookInteractionSummary(interaction), new Vector4(0.84f, 0.76f, 0.50f, 1f));
    }

    private void ArmRelicBookPurchase(AnimusBookDefinition book)
    {
        if (!this.IsAnimusBookUnlocked(book))
        {
            this.SetRouteActionStatus($"{book.Title} is still locked in the planner; finish {this.GetAnimusBookUnlockLabel(book)} first.", new Vector4(0.98f, 0.45f, 0.38f, 1f));
            return;
        }

        this.SetSelectedAnimusBook(book.BookKey);
        this.activeRelicBookInteraction = new RelicBookInteractionState
        {
            Action = RelicBookInteractionAction.PurchaseSelectedBook,
            SelectedBookKey = book.BookKey,
            SelectedBookTitle = book.Title,
            FamilyLabel = book.FamilyLabel,
            FamilyMenuLabel = book.FamilyMenuLabel,
            TargetNpcName = RelicBookVendorName,
            ArmedUtc = DateTime.UtcNow,
            LastActionUtc = DateTime.MinValue,
            LastStatusUtc = DateTime.MinValue,
        };

        this.SetRouteActionStatus($"Relic-book purchase armed for {book.Title}. Target {RelicBookVendorName} and iFate will handle the menu.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
    }

    private void ArmRelicBookDisposal(AnimusBookDefinition book)
    {
        this.SetSelectedAnimusBook(book.BookKey);
        this.activeRelicBookInteraction = new RelicBookInteractionState
        {
            Action = RelicBookInteractionAction.DisposeCurrentBook,
            SelectedBookKey = book.BookKey,
            SelectedBookTitle = book.Title,
            FamilyLabel = book.FamilyLabel,
            FamilyMenuLabel = book.FamilyMenuLabel,
            TargetNpcName = RelicBookVendorName,
            ArmedUtc = DateTime.UtcNow,
            LastActionUtc = DateTime.MinValue,
            LastStatusUtc = DateTime.MinValue,
        };

        this.SetRouteActionStatus($"Relic-book disposal armed. Target {RelicBookVendorName} and iFate will choose the disposal path.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
    }

    private void ClearActiveRelicBookInteraction(string status)
    {
        this.activeRelicBookInteraction = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            this.SetRouteActionStatus(status, new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }
    }

    private unsafe bool TryHandleRelicBookYesNoPrompt(Vector3 playerPosition)
    {
        var interaction = this.activeRelicBookInteraction;
        if (interaction is null
            || !this.CanIssueRelicBookUiAction(interaction)
            || !this.TryGetReadyAddon("SelectYesno", out AddonSelectYesno* addon))
        {
            return false;
        }

        var prompt = ReadYesNoPrompt(addon);
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return false;
        }

        var contextConfirmed = this.IsRelicBookInteractionContextConfirmed(interaction, playerPosition);
        if (!ShouldAcceptRelicBookPrompt(interaction, prompt, contextConfirmed))
        {
            if (contextConfirmed || IsRelicBookPromptRelevant(interaction, prompt))
            {
                this.pluginLog?.Information(
                    "Skipped relic-book yes/no prompt for {BookTitle}; contextConfirmed={ContextConfirmed}; prompt={Prompt}",
                    interaction.SelectedBookTitle,
                    contextConfirmed,
                    prompt);
            }

            return false;
        }

        ((AtkUnitBase*)addon)->FireCallbackInt(0);
        this.RecordRelicBookUiAction(interaction, $"Accepted relic-book confirmation for {interaction.SelectedBookTitle}. Prompt: {prompt}");
        return true;
    }

    private unsafe bool TryHandleRelicBookSelectStringPrompt(Vector3 playerPosition)
    {
        var interaction = this.activeRelicBookInteraction;
        if (interaction is null
            || !this.CanIssueRelicBookUiAction(interaction)
            || !this.TryGetReadyAddon("SelectString", out AddonSelectString* addon))
        {
            return false;
        }

        var unitBase = (AtkUnitBase*)addon;
        var prompt = ReadAddonString(unitBase, 2);
        var choices = ReadSelectStringChoices(unitBase);
        if (choices.Count == 0)
        {
            return false;
        }

        var contextConfirmed = this.IsRelicBookInteractionContextConfirmed(interaction, playerPosition);
        var choiceIndex = ChooseRelicBookChoice(interaction, prompt, choices, contextConfirmed);
        if (!choiceIndex.HasValue)
        {
            if (contextConfirmed || IsRelicBookPromptRelevant(interaction, prompt))
            {
                this.pluginLog?.Information(
                    "No relic-book SelectString choice matched for {BookTitle}; contextConfirmed={ContextConfirmed}; prompt={Prompt}; choices={Choices}",
                    interaction.SelectedBookTitle,
                    contextConfirmed,
                    prompt ?? string.Empty,
                    string.Join(" | ", choices));
            }

            return false;
        }

        unitBase->FireCallbackInt(choiceIndex.Value);
        this.RecordRelicBookUiAction(interaction, $"Selected relic-book menu option for {interaction.SelectedBookTitle}: [{choiceIndex.Value}] {choices[choiceIndex.Value]}. Prompt: {prompt}");
        return true;
    }

    private unsafe bool TryHandleRelicBookSelectIconStringPrompt(Vector3 playerPosition)
    {
        var interaction = this.activeRelicBookInteraction;
        if (interaction is null
            || !this.CanIssueRelicBookUiAction(interaction)
            || !this.TryGetReadyAddon("SelectIconString", out AddonSelectIconString* addon))
        {
            return false;
        }

        var unitBase = (AtkUnitBase*)addon;
        var prompt = ReadAddonString(unitBase, 3);
        var choices = ReadSelectIconStringChoices(unitBase);
        if (choices.Count == 0)
        {
            return false;
        }

        var contextConfirmed = this.IsRelicBookInteractionContextConfirmed(interaction, playerPosition);
        var choiceIndex = ChooseRelicBookChoice(interaction, prompt, choices, contextConfirmed);
        if (!choiceIndex.HasValue)
        {
            if (contextConfirmed || IsRelicBookPromptRelevant(interaction, prompt))
            {
                this.pluginLog?.Information(
                    "No relic-book SelectIconString choice matched for {BookTitle}; contextConfirmed={ContextConfirmed}; prompt={Prompt}; choices={Choices}",
                    interaction.SelectedBookTitle,
                    contextConfirmed,
                    prompt ?? string.Empty,
                    string.Join(" | ", choices));
            }

            return false;
        }

        unitBase->FireCallbackInt(choiceIndex.Value);
        this.RecordRelicBookUiAction(interaction, $"Selected relic-book icon menu option for {interaction.SelectedBookTitle}: [{choiceIndex.Value}] {choices[choiceIndex.Value]}. Prompt: {prompt}");
        return true;
    }

    private unsafe bool TryHandleRelicBookTalkPrompt(Vector3 playerPosition)
    {
        var interaction = this.activeRelicBookInteraction;
        if (interaction is null
            || !this.CanIssueRelicBookUiAction(interaction)
            || !this.TryGetReadyAddon("Talk", out AtkUnitBase* addon)
            || !this.IsRelicBookInteractionContextConfirmed(interaction, playerPosition))
        {
            return false;
        }

        ClickTalkAddon(addon);
        this.RecordRelicBookUiAction(interaction, $"Advanced relic-book dialogue for {interaction.SelectedBookTitle}.");
        return true;
    }

    private unsafe bool TryOpenRelicBookInteraction(Vector3 playerPosition, RelicBookInteractionState interaction)
    {
        if (interaction.WorldInteractionAttempts > 0)
        {
            return false;
        }

        var candidate = this.GetPreferredRelicBookInteractionTarget(playerPosition, interaction.TargetNpcName);
        if (candidate is null)
        {
            return false;
        }

        var targetSystem = TargetSystem.Instance();
        if (targetSystem == null)
        {
            return false;
        }

        targetSystem->OpenObjectInteraction((GameObject*)candidate.Address);
        interaction.WorldInteractionAttempts++;
        interaction.LastActionUtc = DateTime.UtcNow;
        this.pluginLog?.Information(
            "Opening relic-book interaction with {NpcName} for {BookTitle}; distance={Distance:0.0}",
            candidate.Name,
            interaction.SelectedBookTitle,
            Vector3.Distance(playerPosition, candidate.Position));
        this.SetRouteActionStatus($"Interacting with {candidate.Name} for {interaction.SelectedBookTitle}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return true;
    }

    private IGameObject? GetPreferredRelicBookInteractionTarget(Vector3 playerPosition, string targetNpcName)
    {
        var currentTarget = this.targetManager.Target;
        if (this.IsValidRelicBookInteractionTarget(currentTarget, playerPosition, targetNpcName))
        {
            return currentTarget;
        }

        var candidates = this.objectTable
            .Where(candidate => this.IsValidRelicBookInteractionTarget(candidate, playerPosition, targetNpcName))
            .OrderBy(candidate => Vector3.Distance(playerPosition, candidate!.Position))
            .Take(2)
            .ToList();

        return candidates.Count == 1 ? candidates[0] : null;
    }

    private bool IsValidRelicBookInteractionTarget(IGameObject? candidate, Vector3 playerPosition, string targetNpcName)
    {
        if (candidate is null || candidate.Address == IntPtr.Zero || !candidate.IsTargetable)
        {
            return false;
        }

        if (!candidate.ObjectKind.ToString().Contains("Event", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.Equals(candidate.Name.ToString(), targetNpcName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return Vector3.Distance(playerPosition, candidate.Position) <= FateInteractionReachDistance;
    }

    private bool CanIssueRelicBookUiAction(RelicBookInteractionState interaction)
        => (DateTime.UtcNow - interaction.LastActionUtc).TotalSeconds >= FateInteractionActionCooldownSeconds;

    private bool IsRelicBookInteractionContextConfirmed(RelicBookInteractionState interaction, Vector3 playerPosition)
    {
        return interaction.WorldInteractionAttempts > 0
            || interaction.UiActionCount > 0
            || this.IsValidRelicBookInteractionTarget(this.targetManager.Target, playerPosition, interaction.TargetNpcName);
    }

    private static bool ShouldAcceptRelicBookPrompt(RelicBookInteractionState interaction, string prompt, bool contextConfirmed)
    {
        if (ContainsAny(prompt, RelicBookNegativePromptTokens))
        {
            return false;
        }

        if (interaction.Action == RelicBookInteractionAction.DisposeCurrentBook)
        {
            return ContainsAny(prompt, RelicBookDisposeChoiceTokens)
                || (contextConfirmed && IsRelicBookPromptRelevant(interaction, prompt));
        }

        return contextConfirmed || IsRelicBookPromptRelevant(interaction, prompt);
    }

    private static int? ChooseRelicBookChoice(RelicBookInteractionState interaction, string? prompt, IReadOnlyList<string> choices, bool contextConfirmed)
    {
        var promptRelevant = IsRelicBookPromptRelevant(interaction, prompt);
        if (!contextConfirmed && !promptRelevant)
        {
            return null;
        }

        var bestIndex = -1;
        var bestScore = int.MinValue;
        var viableIndices = new List<int>();

        for (var index = 0; index < choices.Count; index++)
        {
            var choice = choices[index];
            if (string.IsNullOrWhiteSpace(choice))
            {
                continue;
            }

            var disposeChoice = ContainsAny(choice, RelicBookDisposeChoiceTokens);
            if (ContainsAny(choice, RelicBookNegativeChoiceTokens) && !disposeChoice)
            {
                continue;
            }

            viableIndices.Add(index);

            var score = 0;
            if (interaction.Action == RelicBookInteractionAction.PurchaseSelectedBook)
            {
                if (!string.IsNullOrWhiteSpace(interaction.SelectedBookTitle) && choice.Contains(interaction.SelectedBookTitle, StringComparison.OrdinalIgnoreCase))
                {
                    score += 320;
                }

                if (!string.IsNullOrWhiteSpace(interaction.FamilyMenuLabel) && choice.Contains(interaction.FamilyMenuLabel, StringComparison.OrdinalIgnoreCase))
                {
                    score += 240;
                }

                if (!string.IsNullOrWhiteSpace(interaction.FamilyLabel) && choice.Contains(interaction.FamilyLabel, StringComparison.OrdinalIgnoreCase))
                {
                    score += 180;
                }

                if (ContainsAny(choice, RelicBookPurchaseChoiceTokens))
                {
                    score += 50;
                }
            }
            else
            {
                if (disposeChoice)
                {
                    score += 320;
                }

                if (choice.Equals("Yes", StringComparison.OrdinalIgnoreCase) || choice.StartsWith("Yes", StringComparison.OrdinalIgnoreCase))
                {
                    score += 60;
                }
            }

            if (promptRelevant)
            {
                score += 20;
            }

            if (contextConfirmed)
            {
                score += 10;
            }

            if (bestIndex < 0 || score > bestScore)
            {
                bestIndex = index;
                bestScore = score;
            }
        }

        if (bestIndex >= 0 && bestScore >= (contextConfirmed ? 10 : 90))
        {
            return bestIndex;
        }

        if (contextConfirmed && viableIndices.Count == 1)
        {
            return viableIndices[0];
        }

        return null;
    }

    private static bool IsRelicBookPromptRelevant(RelicBookInteractionState interaction, string? prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return false;
        }

        if (ContainsAny(prompt, RelicBookPromptTokens))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(interaction.SelectedBookTitle) && prompt.Contains(interaction.SelectedBookTitle, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(interaction.FamilyMenuLabel) && prompt.Contains(interaction.FamilyMenuLabel, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(interaction.FamilyLabel)
            && prompt.Contains(interaction.FamilyLabel, StringComparison.OrdinalIgnoreCase);
    }

    private void RecordRelicBookUiAction(RelicBookInteractionState interaction, string status)
    {
        interaction.UiActionCount++;
        interaction.LastActionUtc = DateTime.UtcNow;
        this.pluginLog?.Information(status);
        this.SetRouteActionStatus(status, new Vector4(0.84f, 0.76f, 0.50f, 1f));
    }

    private bool IsReadyDetectedCompletion(FateCompletionRecord? completion)
        => completion is not null
            && !completion.Applied
            && (this.MapCompletionToEntry(completion) is not null
                || this.TryResolveSelectedAnimusFateObjective(completion.Name, out _, out _));

    private unsafe bool TrySyncAnimusBookProgress(bool showFeedback, out AnimusBookDefinition syncedBook, out string status)
    {
        syncedBook = null!;
        status = string.Empty;

        var detectedActiveBooks = this.GetDetectedActiveAnimusBooks();
        syncedBook = detectedActiveBooks.Count == 1
            ? detectedActiveBooks[0].Book
            : this.GetExplicitlySelectedAnimusBook() ?? this.GetSelectedAnimusBook()!;

        if (syncedBook is null)
        {
            status = "Select an Animus book or hold exactly one active book before syncing notebook progress.";
            return false;
        }

        AddonRelicNoteBook* addon = null;
        var useLiveRelicNote = this.TryGetLiveRelicNote(out var relicNote);
        var useOpenNotebook = !useLiveRelicNote && this.TryGetReadyRelicNotebookAddon(out addon);
        if (!useLiveRelicNote && !useOpenNotebook)
        {
            status = "No live relic-note data is available. Hold an active book or open the in-game relic notebook first.";
            return false;
        }

        return this.TryApplyAnimusBookProgressSync(syncedBook, showFeedback, relicNote, addon, useLiveRelicNote, out status);
    }

    private unsafe bool TrySyncAnimusBookProgressFromLiveNote(AnimusBookDefinition syncedBook, bool showFeedback, out string status)
    {
        status = string.Empty;

        if (!this.TryRequireMatchingActiveAnimusBook(syncedBook, out status))
        {
            return false;
        }

        RelicNote* relicNote = null;
        if (!this.TryGetLiveRelicNote(out relicNote))
        {
            status = $"Live relic-note data is unavailable for {syncedBook.Title}. Hold that book as the active Animus book before starting Route + kill.";
            return false;
        }

        return this.TryApplyAnimusBookProgressSync(syncedBook, showFeedback, relicNote, null, useLiveRelicNote: true, out status);
    }

    private unsafe bool TryApplyAnimusBookProgressSync(AnimusBookDefinition syncedBook, bool showFeedback, RelicNote* relicNote, AddonRelicNoteBook* addon, bool useLiveRelicNote, out string status)
    {
        status = string.Empty;

        var changedObjectives = 0;
        var changed = false;
        foreach (var kind in new[] { AnimusObjectiveKind.Enemy, AnimusObjectiveKind.Dungeon, AnimusObjectiveKind.Fate, AnimusObjectiveKind.Leve })
        {
            var objectives = syncedBook.Objectives.Where(objective => objective.Kind == kind).ToList();
            for (var index = 0; index < objectives.Count; index++)
            {
                var objective = objectives[index];
                var syncedValue = useLiveRelicNote
                    ? this.ReadLiveRelicNoteObjectiveProgress(relicNote, kind, index, objective.TargetCount)
                    : this.ReadRelicNotebookObjectiveProgress(addon, kind, index, objective.TargetCount);
                var state = this.GetOrCreateAnimusObjectiveProgressState(syncedBook, objective);
                if (state.Current == syncedValue && state.Target == objective.TargetCount)
                {
                    continue;
                }

                state.Current = syncedValue;
                state.Target = objective.TargetCount;
                state.CampaignKey = $"animus_book_{syncedBook.BookKey}";
                state.Label = $"{syncedBook.Title}: {objective.Title}";
                state.UpdatedUtc = DateTime.UtcNow;
                changed = true;
                changedObjectives++;
            }
        }

        if (!changed)
        {
            status = $"Notebook sync found no changes for {syncedBook.Title}.";
            if (showFeedback)
            {
                this.ShowToast(status, 2200);
            }

            return true;
        }

        this.configuration.Save();
        status = useLiveRelicNote
            ? $"Synced {changedObjectives} objective slot(s) from live relic-note data for {syncedBook.Title}."
            : $"Synced {changedObjectives} objective slot(s) from the open notebook for {syncedBook.Title}.";
        this.pluginLog?.Information(status);
        if (showFeedback)
        {
            this.ShowToast(status, 2600);
            this.SetRouteActionStatus(status, new Vector4(0.44f, 0.86f, 0.58f, 1f));
        }

        return true;
    }

    private unsafe int ReadLiveRelicNoteObjectiveProgress(RelicNote* relicNote, AnimusObjectiveKind kind, int index, int targetCount)
        => kind switch
        {
            AnimusObjectiveKind.Enemy => Math.Clamp(relicNote->GetMonsterProgress(index), 0, targetCount),
            AnimusObjectiveKind.Dungeon => relicNote->IsDungeonComplete(index) ? targetCount : 0,
            AnimusObjectiveKind.Fate => relicNote->IsFateComplete(index) ? targetCount : 0,
            AnimusObjectiveKind.Leve => relicNote->IsLeveComplete(index) ? targetCount : 0,
            _ => 0,
        };

    private unsafe int ReadRelicNotebookObjectiveProgress(AddonRelicNoteBook* addon, AnimusObjectiveKind kind, int index, int targetCount)
    {
        var node = GetRelicNotebookTargetNode(addon, kind, index);
        if (node.CheckBox != null && node.CheckBox->IsChecked)
        {
            return targetCount;
        }

        if (node.CounterTextNode != null)
        {
            var counterText = NormalizeAddonText(node.CounterTextNode->NodeText.ExtractText());
            if (!string.IsNullOrWhiteSpace(counterText))
            {
                var slash = counterText.IndexOf('/');
                if (slash > 0 && int.TryParse(counterText[..slash].Trim(), out var currentValue))
                {
                    return Math.Clamp(currentValue, 0, targetCount);
                }

                if (int.TryParse(counterText.Trim(), out var directValue))
                {
                    return Math.Clamp(directValue, 0, targetCount);
                }
            }
        }

        return 0;
    }

    private unsafe bool TryGetReadyRelicNotebookAddon(out AddonRelicNoteBook* addon)
    {
        if (this.TryGetReadyAddon("RelicNoteBook", out addon))
        {
            return true;
        }

        if (this.TryGetReadyAddon("RelicNotebook", out addon))
        {
            return true;
        }

        addon = null;
        return false;
    }

    private unsafe bool IsRelicNotebookOpen()
        => this.TryGetReadyRelicNotebookAddon(out _);

    private unsafe bool TryGetLiveRelicNote(out RelicNote* relicNote)
    {
        relicNote = RelicNote.Instance();
        return relicNote != null;
    }

    private unsafe bool HasLiveRelicNoteData()
        => this.TryGetLiveRelicNote(out _);

    private static unsafe AddonRelicNoteBook.TargetNode GetRelicNotebookTargetNode(AddonRelicNoteBook* addon, AnimusObjectiveKind kind, int index)
        => kind switch
        {
            AnimusObjectiveKind.Enemy => index switch
            {
                0 => addon->Enemy0,
                1 => addon->Enemy1,
                2 => addon->Enemy2,
                3 => addon->Enemy3,
                4 => addon->Enemy4,
                5 => addon->Enemy5,
                6 => addon->Enemy6,
                7 => addon->Enemy7,
                8 => addon->Enemy8,
                9 => addon->Enemy9,
                _ => throw new ArgumentOutOfRangeException(nameof(index)),
            },
            AnimusObjectiveKind.Dungeon => index switch
            {
                0 => addon->Dungeon0,
                1 => addon->Dungeon1,
                2 => addon->Dungeon2,
                _ => throw new ArgumentOutOfRangeException(nameof(index)),
            },
            AnimusObjectiveKind.Fate => index switch
            {
                0 => addon->Fate0,
                1 => addon->Fate1,
                2 => addon->Fate2,
                _ => throw new ArgumentOutOfRangeException(nameof(index)),
            },
            AnimusObjectiveKind.Leve => index switch
            {
                0 => addon->Leve0,
                1 => addon->Leve1,
                2 => addon->Leve2,
                _ => throw new ArgumentOutOfRangeException(nameof(index)),
            },
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    private AppliedAnimusFateCreditSummary ApplySelectedAnimusBookFateCredits(IReadOnlyList<FateCompletionRecord> records)
    {
        var plan = this.BuildSelectedAnimusFateCreditPlan(records);
        var objectiveCount = 0;
        var completionCount = 0;

        foreach (var credit in plan)
        {
            var target = Math.Min(credit.Objective.TargetCount, credit.Previous + credit.Count);
            if (target == credit.Previous)
            {
                continue;
            }

            this.SetAnimusObjectiveProgress(credit.Book, credit.Objective, target);
            objectiveCount++;
            completionCount += target - credit.Previous;
        }

        return new AppliedAnimusFateCreditSummary(objectiveCount, completionCount);
    }

    private IReadOnlyList<SelectedAnimusFateCredit> BuildSelectedAnimusFateCreditPlan(IReadOnlyList<FateCompletionRecord> records)
    {
        if (records.Count == 0)
        {
            return [];
        }

        var creditsByObjective = new Dictionary<string, SelectedAnimusFateCredit>(StringComparer.OrdinalIgnoreCase);
        foreach (var record in records)
        {
            if (!this.TryResolveSelectedAnimusFateObjective(record.Name, out var book, out var objective))
            {
                continue;
            }

            if (!creditsByObjective.TryGetValue(objective.ProgressKey, out var existing))
            {
                creditsByObjective[objective.ProgressKey] = new SelectedAnimusFateCredit(book, objective, this.GetAnimusObjectiveCurrent(objective), 1);
                continue;
            }

            creditsByObjective[objective.ProgressKey] = existing with { Count = existing.Count + 1 };
        }

        return creditsByObjective.Values.ToList();
    }

    private bool TryResolveSelectedAnimusFateObjective(string? completionName, out AnimusBookDefinition book, out AnimusObjectiveDefinition objective)
    {
        book = null!;
        objective = null!;

        var selectedBook = this.GetExplicitlySelectedAnimusBook();
        if (selectedBook is null || string.IsNullOrWhiteSpace(completionName))
        {
            return false;
        }

        foreach (var candidate in selectedBook.Objectives)
        {
            if (candidate.Kind != AnimusObjectiveKind.Fate || this.GetAnimusObjectiveCurrent(candidate) >= candidate.TargetCount)
            {
                continue;
            }

            if (!DoesAnimusFateObjectiveMatchName(candidate, completionName))
            {
                continue;
            }

            book = selectedBook;
            objective = candidate;
            return true;
        }

        return false;
    }

    private FateViewModel? FindNextLiveSelectedAnimusBookFateCandidate(DateTime now, string? excludedFateKey = null)
    {
        var selectedBook = this.GetExplicitlySelectedAnimusBook();
        if (selectedBook is null)
        {
            return null;
        }

        foreach (var objective in selectedBook.Objectives)
        {
            if (objective.Kind != AnimusObjectiveKind.Fate || this.GetAnimusObjectiveCurrent(objective) >= objective.TargetCount)
            {
                continue;
            }

            var candidate = this.FindNextLiveSelectedAnimusBookFateCandidate(now, objective, excludedFateKey);
            if (candidate is not null)
            {
                return candidate;
            }
        }

        return null;
    }

    private FateViewModel? FindNextLiveSelectedAnimusBookFateCandidate(DateTime now, AnimusObjectiveDefinition objective, string? excludedFateKey = null)
    {
        foreach (var fate in this.visibleFates)
        {
            if (!this.IsEligibleLiveAnimusFateCandidate(fate, objective, now, excludedFateKey, honorContinuousCooldowns: true))
            {
                continue;
            }

            return fate;
        }

        return null;
    }

    private FateViewModel? FindLiveAnimusFateCandidate(AnimusObjectiveDefinition objective)
    {
        foreach (var fate in this.visibleFates)
        {
            if (!this.IsEligibleLiveAnimusFateCandidate(fate, objective, DateTime.UtcNow, excludedFateKey: null, honorContinuousCooldowns: false))
            {
                continue;
            }

            return fate;
        }

        return null;
    }

    private bool IsEligibleLiveAnimusFateCandidate(FateViewModel fate, AnimusObjectiveDefinition objective, DateTime now, string? excludedFateKey, bool honorContinuousCooldowns)
    {
        if (objective.Kind != AnimusObjectiveKind.Fate || this.GetAnimusObjectiveCurrent(objective) >= objective.TargetCount)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(excludedFateKey)
            && string.Equals(fate.Key, excludedFateKey, StringComparison.Ordinal))
        {
            return false;
        }

        if (fate.TimeRemainingSeconds <= 0 || fate.ProgressPercent >= 100f)
        {
            return false;
        }

        if (honorContinuousCooldowns
            && this.continuousFateSkipUntilUtc.TryGetValue(fate.Key, out var skipUntilUtc)
            && now < skipUntilUtc)
        {
            return false;
        }

        return DoesAnimusFateObjectiveMatchName(objective, fate.Name);
    }

    private static bool DoesAnimusFateObjectiveMatchName(AnimusObjectiveDefinition objective, string fateName)
    {
        var normalizedObjective = NormalizeLookupText(objective.Title);
        var normalizedFateName = NormalizeLookupText(fateName);
        if (string.IsNullOrWhiteSpace(normalizedObjective) || string.IsNullOrWhiteSpace(normalizedFateName))
        {
            return false;
        }

        if (string.Equals(normalizedObjective, normalizedFateName, StringComparison.OrdinalIgnoreCase)
            || normalizedFateName.Contains(normalizedObjective, StringComparison.OrdinalIgnoreCase)
            || normalizedObjective.Contains(normalizedFateName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var objectiveTokens = BuildFateInteractionKeywords(normalizedObjective);
        var fateTokens = BuildFateInteractionKeywords(normalizedFateName);
        return objectiveTokens.Length > 0
            && fateTokens.Length > 0
            && objectiveTokens.All(token => fateTokens.Contains(token, StringComparer.OrdinalIgnoreCase));
    }

    private AnimusBookDefinition? GetExplicitlySelectedAnimusBook()
    {
        var selectedKey = this.configuration.SelectedAnimusBookKey?.Trim();
        return string.IsNullOrWhiteSpace(selectedKey)
            ? null
            : AnimusBookCatalog.FindBook(selectedKey);
    }

    private AnimusBookDefinition? GetSelectedAnimusBook()
    {
        return this.GetExplicitlySelectedAnimusBook()
            ?? AnimusBookCatalog.AllBooks().OrderBy(book => book.SortOrder).FirstOrDefault();
    }

    private void SetSelectedAnimusBook(string bookKey)
    {
        var normalized = bookKey?.Trim() ?? string.Empty;
        if (string.Equals(this.configuration.SelectedAnimusBookKey, normalized, StringComparison.Ordinal))
        {
            return;
        }

        this.configuration.SelectedAnimusBookKey = normalized;
        this.configuration.Save();
    }

    private bool IsAnimusBookUnlocked(AnimusBookDefinition book)
    {
        if (book.InitiallyAvailable || string.IsNullOrWhiteSpace(book.PreviousBookKey))
        {
            return true;
        }

        var previousBook = AnimusBookCatalog.FindBook(book.PreviousBookKey);
        return previousBook is not null && this.IsAnimusBookCompleted(previousBook);
    }

    private bool IsAnimusBookCompleted(AnimusBookDefinition book)
        => book.Objectives.All(objective => this.GetAnimusObjectiveCurrent(objective) >= objective.TargetCount);

    private string GetAnimusBookUnlockLabel(AnimusBookDefinition book)
        => AnimusBookCatalog.FindBook(book.PreviousBookKey)?.Title ?? book.FamilyMenuLabel;

    private int GetAnimusObjectiveCurrent(AnimusObjectiveDefinition objective)
        => this.configuration.FateProgress.FirstOrDefault(progress => string.Equals(progress.ProgressKey, objective.ProgressKey, StringComparison.OrdinalIgnoreCase))?.Current ?? 0;

    private FateProgressState GetOrCreateAnimusObjectiveProgressState(AnimusBookDefinition book, AnimusObjectiveDefinition objective)
    {
        var state = this.configuration.FateProgress.FirstOrDefault(progress => string.Equals(progress.ProgressKey, objective.ProgressKey, StringComparison.OrdinalIgnoreCase));
        if (state is not null)
        {
            return state;
        }

        state = new FateProgressState
        {
            ProgressKey = objective.ProgressKey,
            CampaignKey = $"animus_book_{book.BookKey}",
            Label = $"{book.Title}: {objective.Title}",
            Current = 0,
            Target = objective.TargetCount,
            UpdatedUtc = DateTime.UtcNow,
        };

        this.configuration.FateProgress.Add(state);
        return state;
    }

    private void AdjustAnimusObjectiveProgress(AnimusBookDefinition book, AnimusObjectiveDefinition objective, int delta)
        => this.SetAnimusObjectiveProgress(book, objective, this.GetAnimusObjectiveCurrent(objective) + delta);

    private void SetAnimusObjectiveProgress(AnimusBookDefinition book, AnimusObjectiveDefinition objective, int value)
    {
        var state = this.GetOrCreateAnimusObjectiveProgressState(book, objective);
        var clamped = Math.Clamp(value, 0, objective.TargetCount);
        if (state.Current == clamped && state.Target == objective.TargetCount)
        {
            return;
        }

        state.Current = clamped;
        state.Target = objective.TargetCount;
        state.CampaignKey = $"animus_book_{book.BookKey}";
        state.Label = $"{book.Title}: {objective.Title}";
        state.UpdatedUtc = DateTime.UtcNow;
        this.configuration.Save();
    }

    private void ResetAnimusBookProgress(AnimusBookDefinition book)
    {
        var changed = false;
        foreach (var objective in book.Objectives)
        {
            var state = this.configuration.FateProgress.FirstOrDefault(progress => string.Equals(progress.ProgressKey, objective.ProgressKey, StringComparison.OrdinalIgnoreCase));
            if (state is null || state.Current == 0)
            {
                continue;
            }

            state.Current = 0;
            state.Target = objective.TargetCount;
            state.CampaignKey = $"animus_book_{book.BookKey}";
            state.Label = $"{book.Title}: {objective.Title}";
            state.UpdatedUtc = DateTime.UtcNow;
            changed = true;
        }

        if (changed)
        {
            this.configuration.Save();
            this.SetRouteActionStatus($"Reset planner progress for {book.Title}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }
    }

    private AnimusBookProgress GetAnimusBookProgress(AnimusBookDefinition book)
    {
        var currentTotal = 0;
        var targetTotal = 0;
        var completedObjectives = 0;

        foreach (var objective in book.Objectives)
        {
            var current = Math.Clamp(this.GetAnimusObjectiveCurrent(objective), 0, objective.TargetCount);
            currentTotal += current;
            targetTotal += objective.TargetCount;
            if (current >= objective.TargetCount)
            {
                completedObjectives++;
            }
        }

        return new AnimusBookProgress(currentTotal, targetTotal, completedObjectives, book.Objectives.Count);
    }

    private string GetAnimusObjectiveKindLabel(AnimusObjectiveKind kind)
        => kind switch
        {
            AnimusObjectiveKind.Enemy => "Enemies",
            AnimusObjectiveKind.Dungeon => "Dungeons",
            AnimusObjectiveKind.Fate => "FATEs",
            AnimusObjectiveKind.Leve => "Leves",
            _ => "Objectives",
        };

    private string BuildRelicBookInteractionSummary(RelicBookInteractionState interaction)
    {
        var actionLabel = interaction.Action == RelicBookInteractionAction.DisposeCurrentBook
            ? "Disposal"
            : "Purchase";
        return $"{actionLabel} armed for {interaction.SelectedBookTitle}. Target {interaction.TargetNpcName} and iFate will drive the relevant menu prompts.";
    }

    private sealed class RelicBookInteractionState
    {
        public required RelicBookInteractionAction Action { get; init; }

        public required string SelectedBookKey { get; init; }

        public required string SelectedBookTitle { get; init; }

        public required string FamilyLabel { get; init; }

        public required string FamilyMenuLabel { get; init; }

        public required string TargetNpcName { get; init; }

        public required DateTime ArmedUtc { get; init; }

        public DateTime LastActionUtc { get; set; }

        public DateTime LastStatusUtc { get; set; }

        public int WorldInteractionAttempts { get; set; }

        public int UiActionCount { get; set; }
    }

    private enum RelicBookInteractionAction
    {
        PurchaseSelectedBook = 0,
        DisposeCurrentBook = 1,
    }

    private readonly record struct AnimusBookProgress(int CurrentTotal, int TargetTotal, int CompletedObjectives, int TotalObjectives)
    {
        public float Ratio => TargetTotal <= 0 ? 0f : CurrentTotal / (float)TargetTotal;
    }

    private readonly record struct SelectedAnimusFateCredit(AnimusBookDefinition Book, AnimusObjectiveDefinition Objective, int Previous, int Count);

    private readonly record struct AppliedAnimusFateCreditSummary(int ObjectiveCount, int CompletionCount);
}