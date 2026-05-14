using System.Numerics;

namespace iFate.Services;

public sealed record TeleportState(uint AetheryteId, uint TerritoryTypeRowId, string Name, Vector2 WorldPosition, uint GilCost, System.DateTime StartedUtc, Vector3 StartPosition);
