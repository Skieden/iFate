﻿using System;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;

namespace iFate.Services;

internal interface IUiController
{
    void SetRouteActionStatus(string message, Vector4 color);
    void ShowToast(string message, int durationMs, Vector4 color);
    bool TryExecuteGameCommand(string command);
    bool IsMountedOrMounting();
    bool IsInFlight();
    bool IsDiving();
    void EnsureStopMovement(string source);
    int GetCurrentPlayerLevel();
}
