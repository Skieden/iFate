using System;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Config;
using Dalamud.Hooking;
using Dalamud.Utility.Signatures;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using GatherBuddy.Utilities;

namespace GatherBuddy.AutoGather.Movement;

public class OverrideMovement : IDisposable
{
	private unsafe delegate void RMIWalkDelegate(void* self, float* sumLeft, float* sumForward, float* sumTurnLeft, byte* haveBackwardOrStrafe, byte* a6, byte bAdditiveUnk);

	private unsafe delegate void RMIFlyDelegate(void* self, PlayerMoveControllerFlyInput* result);

	public bool IgnoreUserInput;

	public Vector3 DesiredPosition;

	public float Precision = 0.01f;

	private bool _legacyMode;

	[Signature("E8 ?? ?? ?? ?? 80 7B 3E 00 48 8D 3D")]
	private Hook<RMIWalkDelegate> _rmiWalkHook;

	[Signature("E8 ?? ?? ?? ?? 0F B6 0D ?? ?? ?? ?? B8")]
	private Hook<RMIFlyDelegate> _rmiFlyHook;

	public bool Enabled
	{
		get
		{
			return _rmiWalkHook.IsEnabled;
		}
		set
		{
			if (value)
			{
				_rmiWalkHook.Enable();
				_rmiFlyHook.Enable();
			}
			else
			{
				_rmiWalkHook.Disable();
				_rmiFlyHook.Disable();
			}
		}
	}

	public OverrideMovement()
	{
		Dalamud.Hooking.InitializeFromAttributes((object)this);
		Logger log = GatherBuddy.Log;
		Logger logger = log;
		bool isEnabled;
		Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(19, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("RMIWalk address: 0x");
			builder.AppendFormatted(_rmiWalkHook.Address, "X");
		}
		logger.Information(builder);
		log = GatherBuddy.Log;
		Logger logger2 = log;
		Logger.InformationInterpolatedStringHandler builder2 = new Logger.InformationInterpolatedStringHandler(18, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder2.AppendLiteral("RMIFly address: 0x");
			builder2.AppendFormatted(_rmiFlyHook.Address, "X");
		}
		logger2.Information(builder2);
		Dalamud.GameConfig.UiControlChanged += OnConfigChanged;
		UpdateLegacyMode();
	}

	public void Dispose()
	{
		Dalamud.GameConfig.UiControlChanged -= OnConfigChanged;
		_rmiWalkHook.Dispose();
		_rmiFlyHook.Dispose();
	}

	private unsafe void RMIWalkDetour(void* self, float* sumLeft, float* sumForward, float* sumTurnLeft, byte* haveBackwardOrStrafe, byte* a6, byte bAdditiveUnk)
	{
		_rmiWalkHook.Original(self, sumLeft, sumForward, sumTurnLeft, haveBackwardOrStrafe, a6, bAdditiveUnk);
		if (bAdditiveUnk == 0 && !Dalamud.Conditions[(ConditionFlag)70] && (IgnoreUserInput || (*sumLeft == 0f && *sumForward == 0f)))
		{
			(Angle, Angle)? tuple = DirectionToDestination(allowVertical: false);
			if (tuple.HasValue)
			{
				Vector2 vector = tuple.Value.Item1.ToDirection();
				*sumLeft = vector.X;
				*sumForward = vector.Y;
			}
		}
	}

	private unsafe void RMIFlyDetour(void* self, PlayerMoveControllerFlyInput* result)
	{
		_rmiFlyHook.Original(self, result);
		if (IgnoreUserInput || (result->Forward == 0f && result->Left == 0f && result->Up == 0f))
		{
			(Angle, Angle)? tuple = DirectionToDestination(allowVertical: true);
			if (tuple.HasValue)
			{
				Vector2 vector = tuple.Value.Item1.ToDirection();
				result->Forward = vector.Y;
				result->Left = vector.X;
				result->Up = tuple.Value.Item2.Rad;
			}
		}
	}

	private unsafe (Angle h, Angle v)? DirectionToDestination(bool allowVertical)
	{
		IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
		if (localPlayer == null)
		{
			return null;
		}
		Vector3 dir = DesiredPosition - ((IGameObject)localPlayer).Position;
		if (dir.LengthSquared() <= Precision * Precision)
		{
			return null;
		}
		Angle angle = Angle.FromDirectionXZ(dir);
		Angle item = (allowVertical ? Angle.FromDirection(new Vector2(dir.Y, new Vector2(dir.X, dir.Z).Length())) : default(Angle));
		Angle angle2 = (_legacyMode ? (((CameraEx*)((CameraManager)CameraManager.Instance()).GetActiveCamera())->DirH.Radians() + 180.Degrees()) : ((IGameObject)localPlayer).Rotation.Radians());
		return (angle - angle2, item);
	}

	private void OnConfigChanged(object? sender, ConfigChangeEvent evt)
	{
		UpdateLegacyMode();
	}

	private void UpdateLegacyMode()
	{
		uint num = default(uint);
		_legacyMode = Dalamud.GameConfig.UiControl.TryGetUInt("MoveMode", ref num) && num == 1;
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(19, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("Legacy mode is now ");
			builder.AppendFormatted(_legacyMode ? "enabled" : "disabled");
		}
		log.Information(builder);
	}
}
