using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Statuses;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;

namespace GatherBuddy.Helpers;

public static class Player
{
	public static IPlayerCharacter? Object => Dalamud.Objects.LocalPlayer;

	[MemberNotNullWhen(true, "Object")]
	public static bool Available
	{
		[MemberNotNullWhen(true, "Object")]
		get
		{
			return Dalamud.Objects.LocalPlayer != null;
		}
	}

	public static IReadOnlyCollection<IStatus> Status
	{
		get
		{
			IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
			IReadOnlyCollection<IStatus> readOnlyCollection = (IReadOnlyCollection<IStatus>)((localPlayer != null) ? ((IBattleChara)localPlayer).StatusList : null);
			return (IReadOnlyCollection<IStatus>)(((object)readOnlyCollection) ?? ((object)Array.Empty<IStatus>()));
		}
	}

	public static int Level
	{
		get
		{
			IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
			if (localPlayer == null)
			{
				return 0;
			}
			return ((ICharacter)localPlayer).Level;
		}
	}

	public static uint Job
	{
		get
		{
			//IL_0010: Unknown result type (might be due to invalid IL or missing references)
			//IL_0015: Unknown result type (might be due to invalid IL or missing references)
			IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
			if (localPlayer == null)
			{
				return 0u;
			}
			return ((ICharacter)localPlayer).ClassJob.RowId;
		}
	}

	public static Vector3 Position
	{
		get
		{
			if (!Available)
			{
				return Vector3.Zero;
			}
			return ((IGameObject)Object).Position;
		}
	}

	public static float Rotation
	{
		get
		{
			if (!Available)
			{
				return 0f;
			}
			return ((IGameObject)Object).Rotation;
		}
	}

	public static string? CurrentWorld
	{
		get
		{
			//IL_0010: Unknown result type (might be due to invalid IL or missing references)
			//IL_0015: Unknown result type (might be due to invalid IL or missing references)
			//IL_002b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0030: Unknown result type (might be due to invalid IL or missing references)
			//IL_0033: Unknown result type (might be due to invalid IL or missing references)
			//IL_0038: Unknown result type (might be due to invalid IL or missing references)
			IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
			if (localPlayer == null)
			{
				return null;
			}
			World? valueNullable = localPlayer.CurrentWorld.ValueNullable;
			if (!valueNullable.HasValue)
			{
				return null;
			}
			World valueOrDefault = valueNullable.GetValueOrDefault();
			return ((object)((World)(ref valueOrDefault)).Name/*cast due to .constrained prefix*/).ToString();
		}
	}

	public static uint Territory => Dalamud.ClientState.TerritoryType;

	public static bool Interactable
	{
		get
		{
			if (Available)
			{
				return ((IGameObject)Object).IsTargetable;
			}
			return false;
		}
	}

	public unsafe static float AnimationLock => ((float*)ActionManager.Instance())[2];

	public static bool IsAnimationLocked => AnimationLock > 0f;
}
