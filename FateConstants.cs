﻿using System.Text.RegularExpressions;

namespace iFate;

public static class FateConstants
{
    public static readonly Regex InteractionWhitespace = new(@"\s+", RegexOptions.Compiled);
    public static readonly Regex InteractionKeywordRegex = new(@"[A-Za-z0-9']+", RegexOptions.Compiled);

    public static readonly string[] PromptPositiveTokens =
    [
        "fate", "join", "participate", "accept", "begin", "start", "ready", "commence", "aid", "assist", "help", "protect", "defend", "challenge", "undertake", "proceed", "sync",
        "soup", "barometz"
    ];

    public static readonly string[] PromptNegativeTokens =
    [
        "abandon", "cancel", "decline", "delete", "discard", "exchange", "leave", "purchase", "quit", "repair", "replace", "return to", "sell", "stop", "teleport", "ticket", "withdraw"
    ];

    public static readonly string[] ChoicePositiveTokens =
    [
        "accept", "aid", "assist", "begin", "challenge", "commence", "continue", "defend", "help", "join", "participate", "prepare", "proceed", "ready", "start", "undertake", "yes"
    ];

    public static readonly string[] ChoiceNegativeTokens =
    [
        "abandon", "back", "cancel", "decline", "exit", "later", "leave", "never mind", "no", "not now", "nothing", "quit", "stop", "withdraw"
    ];

    public const float InteractionReachDistance = 6f;
    public const float InteractionDestinationTolerance = 18f;
    public const double InteractionActionCooldownSeconds = 0.75d;
    public const double InteractionCompletionSeconds = 1.5d;
    public const double InteractionIdleTimeoutSeconds = 6d;
    public const double InteractionSessionTimeoutSeconds = 450d;
    public const double InteractionMissingLiveFateGraceSeconds = 2d;
    public const double InteractionStaleDialogClearSeconds = 8d;
    public const double LevelSyncRetrySeconds = 2d;
    public const int LevelSyncMaxAttempts = 3;
    public const double InteractionLiveDebugIntervalSeconds = 2.5d;
    public const double InteractionMissingDebugIntervalSeconds = 8d;
}
