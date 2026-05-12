using System.Numerics;
using System;

namespace iFate.Services;

public sealed record AetheryteRouteHint(uint AetheryteId, uint TerritoryTypeRowId, string Name, Vector2 WorldPosition, float WorldDistance, uint GilCost, bool IsFavourite, string TeleportCommand);

public sealed record ManualTeleportState(AetheryteRouteHint TeleportHint, DateTime StartedUtc, Vector3 StartPosition);
