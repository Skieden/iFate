using System;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.Game;
using GatherBuddy.CustomInfo;
using GatherBuddy.Helpers;
using GatherBuddy.Plugin;

namespace GatherBuddy.AutoGather.Movement;

public sealed class AdvancedUnstuck : IDisposable
{
	private const double UnstuckDuration = 1.0;

	private const double CheckExpiration = 1.0;

	private const float MinMovementDistance = 2f;

	private readonly OverrideMovement _movementController = new OverrideMovement();

	private DateTime _lastMovement;

	private DateTime _unstuckStart;

	private DateTime _lastCheck;

	private DateTime _lastJumpAttempt;

	private Vector3 _lastPosition;

	public bool IsRunning => _movementController.Enabled;

	public bool Check(Vector3 destination, bool isPathing)
	{
		if (IsRunning)
		{
			return false;
		}
		DateTime now = DateTime.Now;
		if (now.Subtract(_unstuckStart).TotalSeconds < (double)GatherBuddy.Config.AutoGatherConfig.NavResetCooldown || destination == default(Vector3))
		{
			_lastCheck = DateTime.MinValue;
			return true;
		}
		DateTime lastCheck = _lastCheck;
		_lastCheck = now;
		if (now.Subtract(lastCheck).TotalSeconds > 1.0)
		{
			_lastPosition = Player.Position;
			_lastMovement = now;
			return true;
		}
		if (isPathing)
		{
			if (_lastPosition.DistanceToPlayer() >= 2f)
			{
				_lastPosition = Player.Position;
				_lastMovement = now;
			}
			else if (now.Subtract(_lastMovement).TotalSeconds > (double)GatherBuddy.Config.AutoGatherConfig.NavResetThreshold)
			{
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.WarningInterpolatedStringHandler builder = new Logger.WarningInterpolatedStringHandler(67, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Advanced Unstuck: the character is stuck. Moved ");
					builder.AppendFormatted(_lastPosition.DistanceToPlayer());
					builder.AppendLiteral(" yalms in ");
					builder.AppendFormatted(now.Subtract(_lastMovement).TotalSeconds);
					builder.AppendLiteral(" seconds.");
				}
				log.Warning(builder);
				if (now.Subtract(_lastJumpAttempt).TotalSeconds > (double)GatherBuddy.Config.AutoGatherConfig.NavResetCooldown * 2.0 && IsJumpPossible())
				{
					_lastMovement = (_lastJumpAttempt = now);
					_lastPosition = Player.Position;
					Jump();
				}
				else
				{
					Start();
				}
			}
		}
		else
		{
			_lastPosition = Player.Position;
			_lastMovement = now;
		}
		return !IsRunning;
	}

	public void Force()
	{
		if (!IsRunning)
		{
			GatherBuddy.Log.Warning("Advanced Unstuck: force start.");
			Start();
		}
	}

	public void ForceFishing()
	{
		if (!IsRunning)
		{
			GatherBuddy.Log.Warning("Advanced Unstuck: force start for fishing (finding landable spot).");
			StartFishing();
		}
	}

	private unsafe bool IsJumpPossible()
	{
		if (Dalamud.Conditions[(ConditionFlag)77] || Dalamud.Conditions[(ConditionFlag)81] || Dalamud.Conditions[(ConditionFlag)48])
		{
			return false;
		}
		ActionManager* ptr = ActionManager.Instance();
		if (ptr == null)
		{
			return false;
		}
		return ((ActionManager)ptr).GetActionStatus((ActionType)5, 2u, 3758096384uL, true, true, (uint*)null) == 0;
	}

	private unsafe void Jump()
	{
		GatherBuddy.Log.Debug("Advanced Unstuck: trying jump.");
		((ActionManager)ActionManager.Instance()).UseAction((ActionType)5, 2u, 3758096384uL, 0u, (UseActionMode)0, 0u, (bool*)null);
	}

	private void Start()
	{
		//IL_006f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0079: Expected O, but got Unknown
		Random rng = new Random();
		Vector3 desiredPosition = Player.Position + Vector3.Normalize(new Vector3(rnd(), rnd(), rnd())) * 25f;
		_movementController.DesiredPosition = desiredPosition;
		_movementController.Enabled = true;
		_unstuckStart = DateTime.Now;
		Dalamud.Framework.Update += new OnUpdateDelegate(RunningUpdate);
		float rnd()
		{
			return (float)((rng.Next(2) != 0) ? 1 : (-1)) * rng.NextSingle();
		}
	}

	private void StartFishing()
	{
		//IL_0259: Unknown result type (might be due to invalid IL or missing references)
		//IL_0263: Expected O, but got Unknown
		if (!VNavmesh.Enabled || VNavmesh.Query.Mesh.PointOnFloor == null)
		{
			GatherBuddy.Log.Error("vNavmesh mesh query not available, cannot unstuck for fishing safely");
			return;
		}
		new Random();
		Vector3 vector = default(Vector3);
		for (int i = 15; i <= 60; i += 5)
		{
			for (int j = 0; j < 16; j++)
			{
				float num = (float)((double)j * Math.PI * 2.0 / 16.0);
				Vector3 vector2 = new Vector3((float)Math.Cos(num) * (float)i, 0f, (float)Math.Sin(num) * (float)i);
				Vector3 arg = Player.Position + vector2;
				bool isEnabled;
				try
				{
					Vector3? vector3 = VNavmesh.Query.Mesh.PointOnFloor(arg, arg2: true, 50f);
					if (!vector3.HasValue || !(vector3.Value != default(Vector3)))
					{
						continue;
					}
					float num2 = Vector3.Distance(vector3.Value, Player.Position);
					float num3 = Math.Abs(vector3.Value.Y - arg.Y);
					if (num2 > 10f && num3 < 30f)
					{
						vector = vector3.Value;
						Logger log = GatherBuddy.Log;
						Logger logger = log;
						Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(68, 2, log, out isEnabled);
						if (isEnabled)
						{
							builder.AppendLiteral("[Fishing Unstuck] Found landable position at ");
							builder.AppendFormatted(num2, "F1");
							builder.AppendLiteral("y away (height diff: ");
							builder.AppendFormatted(num3, "F1");
							builder.AppendLiteral("y)");
						}
						logger.Information(builder);
						break;
					}
				}
				catch (Exception ex)
				{
					Logger log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(42, 3, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("Error querying mesh at distance ");
						builder2.AppendFormatted(i);
						builder2.AppendLiteral(", angle ");
						builder2.AppendFormatted(j);
						builder2.AppendLiteral(": ");
						builder2.AppendFormatted(ex.Message);
					}
					logger2.Debug(builder2);
				}
			}
			if (vector != default(Vector3))
			{
				break;
			}
		}
		if (vector == default(Vector3))
		{
			GatherBuddy.Log.Error("[Fishing Unstuck] CRITICAL: Could not find any landable position within 60y. Manual intervention required.");
			return;
		}
		_movementController.DesiredPosition = vector;
		_movementController.Enabled = true;
		_unstuckStart = DateTime.Now;
		Dalamud.Framework.Update += new OnUpdateDelegate(RunningUpdate);
	}

	private void RunningUpdate(IFramework framework)
	{
		if (DateTime.Now.Subtract(_unstuckStart).TotalSeconds > 1.0)
		{
			Stop();
		}
	}

	private void Stop()
	{
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Expected O, but got Unknown
		_movementController.Enabled = false;
		_lastCheck = DateTime.MinValue;
		Dalamud.Framework.Update -= new OnUpdateDelegate(RunningUpdate);
	}

	public void Dispose()
	{
		Stop();
		_movementController.Dispose();
	}
}
