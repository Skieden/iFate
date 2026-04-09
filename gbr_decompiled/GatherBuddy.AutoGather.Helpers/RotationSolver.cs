using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Statuses;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.Game;
using GatherBuddy.AutoGather.AtkReaders;
using GatherBuddy.CustomInfo;
using GatherBuddy.Enums;
using GatherBuddy.Helpers;
using Lumina.Excel.Sheets;

namespace GatherBuddy.AutoGather.Helpers;

internal static class RotationSolver
{
	[Flags]
	private enum EffectType : byte
	{
		None = 0,
		TwelvesBounty = 1,
		Bountiful = 2,
		Yield1 = 4,
		Yield2 = 8,
		GivingLand = 0x10,
		Gift1 = 0x20,
		Gift2 = 0x40,
		Tidings = 0x80
	}

	private sealed record GlobalState
	{
		public uint PlayerJob { get; init; }

		public int PlayerLevel { get; init; }

		public uint MaxGP { get; init; }

		public uint InitialGP { get; init; }

		public int MaxIntegrity { get; init; }

		public int BountifulYield { get; init; }

		public int BountyYield { get; init; }

		public bool IsCrystal { get; init; }

		public bool OptimizeForCost { get; init; }

		public List<SolverAction> AvailableActions { get; init; } = new List<SolverAction>();

		public Stack<AutoGather.Actions.BaseAction?> UsedActions { get; init; } = new Stack<AutoGather.Actions.BaseAction>();

		public uint BestYield { get; set; }

		public uint BaselineYield { get; set; }

		public uint BaseBoonChance { get; set; }

		public int BestGP { get; set; }

		public List<AutoGather.Actions.BaseAction?> BestActions { get; init; } = new List<AutoGather.Actions.BaseAction>();

		public ulong Iterations { get; set; }

		public uint GPRegenPerHit { get; init; }

		public uint GPRegenPerTick { get; init; }

		public bool SpendGPOnBestNodesOnly { get; set; }

		public GlobalState(GlobalState other)
		{
			AvailableActions = other.AvailableActions;
			BaseBoonChance = other.BaseBoonChance;
			BaselineYield = other.BaselineYield;
			BestGP = other.BestGP;
			BestYield = other.BestYield;
			BestActions = other.BestActions.ToList();
			BountifulYield = other.BountifulYield;
			BountyYield = other.BountyYield;
			GPRegenPerHit = other.GPRegenPerHit;
			GPRegenPerTick = other.GPRegenPerTick;
			InitialGP = other.InitialGP;
			IsCrystal = other.IsCrystal;
			Iterations = other.Iterations;
			MaxGP = other.MaxGP;
			MaxIntegrity = other.MaxIntegrity;
			OptimizeForCost = other.OptimizeForCost;
			PlayerJob = other.PlayerJob;
			PlayerLevel = other.PlayerLevel;
			SpendGPOnBestNodesOnly = other.SpendGPOnBestNodesOnly;
			UsedActions = new Stack<AutoGather.Actions.BaseAction>(other.UsedActions.Reverse());
		}

		public GlobalState()
		{
		}
	}

	private readonly record struct State
	{
		public required GlobalState Global { get; init; }

		public uint TotalYield { get; init; }

		public ushort GP { get; init; }

		public byte Integrity { get; init; }

		public byte BoonChance { get; init; }

		public byte Yield { get; init; }

		public byte BoonYield { get; init; }

		public EffectType Effects { get; init; }

		public byte RestoredGP { get; init; }

		public State()
		{
			Global = null;
			TotalYield = 0u;
			GP = 0;
			Integrity = 0;
			BoonChance = 0;
			Yield = 0;
			BoonYield = 0;
			Effects = EffectType.None;
			RestoredGP = 0;
		}
	}

	private class SolverAction
	{
		public delegate bool CheckDelegate(State state);

		public delegate State ExecuteDelegate(State state);

		private readonly AutoGather.Actions.BaseAction? _action;

		private readonly CheckDelegate _check;

		private readonly ExecuteDelegate _execute;

		private readonly EffectType _effect;

		private readonly bool _singleUse;

		public AutoGather.Actions.BaseAction? Action => _action;

		public EffectType Effect => _effect;

		public SolverAction(AutoGather.Actions.BaseAction? Action, CheckDelegate Check, ExecuteDelegate Execute, EffectType Effect, bool SingleUse)
		{
			_action = Action;
			_check = Check;
			_execute = Execute;
			_effect = Effect;
			_singleUse = SingleUse;
		}

		public bool Filter(ItemSlot slot)
		{
			if (_action == null)
			{
				return true;
			}
			if (_action.MinLevel > Player.Level)
			{
				return false;
			}
			if (_action.QuestId != 0 && !QuestManager.IsQuestComplete(_action.QuestId))
			{
				return false;
			}
			if (_action.EffectType == AutoGather.Actions.EffectType.CrystalsYield && !slot.Item.IsCrystal)
			{
				return false;
			}
			AutoGather.Actions.EffectType effectType = _action.EffectType;
			bool flag = ((effectType == AutoGather.Actions.EffectType.BoonYield || effectType == AutoGather.Actions.EffectType.BoonChance) ? true : false);
			if (flag && slot.BoonChance <= 0)
			{
				return false;
			}
			effectType = _action.EffectType;
			if (effectType != AutoGather.Actions.EffectType.Other && effectType != AutoGather.Actions.EffectType.GatherChance && slot.IsRare)
			{
				return false;
			}
			if (_action == AutoGather.Actions.GivingLand && !AutoGather.IsGivingLandOffCooldown)
			{
				return false;
			}
			if (_action == AutoGather.Actions.TwelvesBounty && ((Player.Level < 50 && slot.Item.Level == 50) || (Player.Level < 41 && slot.Item.Level == 25)))
			{
				return false;
			}
			return true;
		}

		public bool Check(State state)
		{
			if ((_action?.GpCost ?? 0) <= state.GP && (_effect & state.Effects) == 0 && (_singleUse || state.TotalYield == 0 || state.GP - state.RestoredGP < _action?.GpCost))
			{
				return _check(state);
			}
			return false;
		}

		public State Execute(State state)
		{
			return _execute(state with
			{
				GP = (ushort)(state.GP - (_action?.GpCost ?? 0)),
				Effects = (state.Effects | _effect)
			});
		}
	}

	private const uint MaxYieldDiffPercent = 10u;

	private const int GivingLandYield = 20;

	private const int KeepGPBelowMaxMinus = 50;

	private const uint GPRegenQuestId = 68160u;

	private static readonly SolverAction[] SolverActions = new SolverAction[10]
	{
		new SolverAction(AutoGather.Actions.TwelvesBounty, (State x) => true, (State s) => s with
		{
			Yield = (byte)(s.Yield + s.Global.BountyYield)
		}, EffectType.TwelvesBounty, SingleUse: false),
		new SolverAction(AutoGather.Actions.SolidAge, (State x) => x.Integrity < x.Global.MaxIntegrity - 1, SolidAge, EffectType.None, SingleUse: true),
		new SolverAction(AutoGather.Actions.Yield1, (State x) => (x.Effects & EffectType.Yield2) == 0, (State s) => s with
		{
			Yield = (byte)(s.Yield + 1)
		}, EffectType.Yield1, SingleUse: false),
		new SolverAction(AutoGather.Actions.Yield2, (State x) => (x.Effects & EffectType.Yield1) == 0, (State s) => s with
		{
			Yield = (byte)(s.Yield + 2)
		}, EffectType.Yield2, SingleUse: false),
		new SolverAction(AutoGather.Actions.Gift1, (State x) => true, (State s) => s with
		{
			BoonChance = (byte)Math.Min(s.BoonChance + 10, 100)
		}, EffectType.Gift1, SingleUse: false),
		new SolverAction(AutoGather.Actions.Gift2, (State x) => true, (State s) => s with
		{
			BoonChance = (byte)Math.Min(s.BoonChance + 30, 100)
		}, EffectType.Gift2, SingleUse: false),
		new SolverAction(AutoGather.Actions.Tidings, (State x) => true, (State s) => s with
		{
			BoonYield = 2
		}, EffectType.Tidings, SingleUse: false),
		new SolverAction(AutoGather.Actions.Bountiful, (State x) => true, (State s) => s, EffectType.Bountiful, SingleUse: true),
		new SolverAction(AutoGather.Actions.GivingLand, (State x) => true, (State s) => s with
		{
			Yield = (byte)(s.Yield + 20)
		}, EffectType.GivingLand, SingleUse: false),
		new SolverAction(null, (State x) => true, Gather, EffectType.None, SingleUse: true)
	};

	private unsafe static float TheGivingLandCooldown
	{
		get
		{
			//IL_002e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0033: Unknown result type (might be due to invalid IL or missing references)
			if (!Dalamud.Framework.IsInFrameworkUpdateThread)
			{
				GatherBuddy.Log.Error("BUG: RotationSolver.TheGivingLandCooldown is accessed from a worker thread.");
				return 0f;
			}
			Action botanist = AutoGather.Actions.GivingLand.Actions.Botanist;
			int num = ((Action)(ref botanist)).CooldownGroup - 1;
			RecastDetail* recastGroupDetail = ((ActionManager)ActionManager.Instance()).GetRecastGroupDetail(num);
			return ((RecastDetail)recastGroupDetail).Total - ((RecastDetail)recastGroupDetail).Elapsed;
		}
	}

	private static State SolidAge(State state)
	{
		state = state with
		{
			Integrity = (byte)(state.Integrity + 1)
		};
		if (state.Global.PlayerLevel >= 90)
		{
			state = state with
			{
				TotalYield = state.TotalYield + (uint)(state.Yield * 1000 + state.BoonYield * state.BoonChance * 10) / 2u
			};
		}
		return state;
	}

	private static State Gather(State state)
	{
		state = state with
		{
			TotalYield = state.TotalYield + (uint)(state.Yield * 1000 + state.BoonYield * state.BoonChance * 10),
			Integrity = (byte)(state.Integrity - 1),
			GP = (ushort)Math.Min(state.GP + state.Global.GPRegenPerHit, state.Global.MaxGP),
			RestoredGP = (byte)(state.RestoredGP + Math.Min(state.Global.GPRegenPerHit, state.Global.MaxGP - state.GP))
		};
		if ((state.Effects & EffectType.Bountiful) != EffectType.None)
		{
			state = state with
			{
				TotalYield = state.TotalYield + (uint)(state.Global.BountifulYield * 1000),
				Effects = (state.Effects ^ EffectType.Bountiful)
			};
		}
		return state;
	}

	private static void SolveInternal(State state)
	{
		if (state.Integrity == 0)
		{
			state.Global.Iterations++;
			if (state.Global.OptimizeForCost)
			{
				uint num2;
				uint num3;
				checked
				{
					uint num = state.TotalYield - state.Global.BaselineYield;
					num2 = state.Global.InitialGP + state.RestoredGP - state.GP;
					num3 = ((num2 != 0) ? ((uint)unchecked(checked(unchecked((long)num) * 100L) / num2)) : 0u);
				}
				if (state.Global.BestYield == 0 || num3 > state.Global.BestYield || (num3 == state.Global.BestYield && num2 > state.Global.BestGP))
				{
					state.Global.BestYield = num3;
					state.Global.BestGP = (int)num2;
					state.Global.BestActions.Clear();
					state.Global.BestActions.AddRange(state.Global.UsedActions);
				}
			}
			else if (state.TotalYield > state.Global.BestYield || (state.TotalYield == state.Global.BestYield && state.GP > state.Global.BestGP))
			{
				state.Global.BestYield = state.TotalYield;
				state.Global.BestGP = state.GP;
				state.Global.BestActions.Clear();
				state.Global.BestActions.AddRange(state.Global.UsedActions);
			}
			return;
		}
		foreach (SolverAction availableAction in state.Global.AvailableActions)
		{
			if (availableAction.Check(state))
			{
				state.Global.UsedActions.Push(availableAction.Action);
				SolveInternal(availableAction.Execute(state));
				state.Global.UsedActions.Pop();
			}
		}
	}

	public static async Task<IEnumerable<AutoGather.Actions.BaseAction?>> SolveAsync(ItemSlot slot, ConfigPreset config, GatheringReader gatheringWindow)
	{
		if (slot.IsRare)
		{
			return Array.Empty<AutoGather.Actions.BaseAction>();
		}
		Stopwatch timer = new Stopwatch();
		timer.Start();
		bool flag = QuestManager.IsQuestComplete(68160u);
		GlobalState globalState = new GlobalState();
		globalState.PlayerJob = Player.Job;
		globalState.PlayerLevel = Player.Level;
		globalState.MaxGP = ((ICharacter)Player.Object).MaxGp;
		globalState.InitialGP = ((ICharacter)Player.Object).CurrentGp;
		globalState.MaxIntegrity = gatheringWindow.IntegrityMax;
		globalState.BountifulYield = AutoGather.CalculateBountifulBonus(slot.Item);
		globalState.BountyYield = ((Player.Level >= 71) ? 3 : 2);
		globalState.IsCrystal = slot.Item.IsCrystal;
		globalState.OptimizeForCost = slot.Item.NodeType == NodeType.Regular;
		globalState.AvailableActions = SolverActions.Where((SolverAction a) => a.Filter(slot)).ToList();
		uint gPRegenPerTick;
		if (flag)
		{
			int level = Player.Level;
			uint num = ((level >= 83) ? 8u : ((level < 80) ? 6u : 7u));
			gPRegenPerTick = num;
		}
		else
		{
			gPRegenPerTick = 5u;
		}
		globalState.GPRegenPerTick = gPRegenPerTick;
		globalState.GPRegenPerHit = ((flag && Player.Level >= 80) ? 6u : 5u);
		globalState.SpendGPOnBestNodesOnly = config.SpendGPOnBestNodesOnly;
		int baseBoonChance;
		if (slot.BoonChance <= 0)
		{
			baseBoonChance = 0;
		}
		else
		{
			GatheringItem gatheringData = slot.Item.GatheringData;
			baseBoonChance = (int)CalculateBoonChance(((GatheringItem)(ref gatheringData)).GatheringItemLevel.RowId);
		}
		globalState.BaseBoonChance = (uint)baseBoonChance;
		GlobalState global = globalState;
		State state = new State
		{
			Global = global,
			TotalYield = 0u,
			GP = (ushort)((ICharacter)Player.Object).CurrentGp,
			Integrity = (byte)gatheringWindow.IntegrityRemaining,
			BoonChance = (byte)Math.Max((int)slot.BoonChance, 0),
			Yield = (byte)((uint)(slot.Yield - (Player.Status.Any((IStatus s) => s.StatusId == AutoGather.Actions.BountifulII.EffectId || s.StatusId == AutoGather.Actions.Bountiful.EffectId) ? global.BountifulYield : 0) + (slot.HasGivingLandBuff ? 20 : 0)) - (slot.HasBonus ? 1u : 0u)),
			BoonYield = (byte)((!Player.Status.Any((IStatus s) => s.StatusId == AutoGather.Actions.Tidings.EffectId)) ? 1u : 2u),
			Effects = (EffectType)((uint)(from s in Player.Status
				join a in SolverActions on s.StatusId equals a.Action?.EffectId ?? 0
				select a.Effect).Aggregate(EffectType.None, (EffectType a, EffectType b) => a | b) | (uint)(Player.Status.Any((IStatus s) => s.StatusId == AutoGather.Actions.BountifulII.EffectId) ? 2 : 0))
		};
		NodeType nodeType = slot.Item.NodeType;
		bool isEnabled = ((nodeType == NodeType.Unspoiled || nodeType - 3 <= NodeType.Unspoiled) ? true : false);
		if (isEnabled)
		{
			await Task.Run(delegate
			{
				SolveInternal(state);
			});
		}
		else
		{
			if (slot.Item.NodeType != NodeType.Regular)
			{
				List<AutoGather.Actions.BaseAction> list = new List<AutoGather.Actions.BaseAction>();
				list.AddRange(Enumerable.Repeat<AutoGather.Actions.BaseAction>(null, state.Integrity));
				return new _003C_003Ez__ReadOnlyList<AutoGather.Actions.BaseAction>(list);
			}
			await SolveForRegularNodes(state);
		}
		global.BestActions.Reverse();
		timer.Stop();
		Logger log = GatherBuddy.Log;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(66, 4, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("Rotation solver: simulated ");
			builder.AppendFormatted(global.Iterations);
			builder.AppendLiteral(" sequences in ");
			builder.AppendFormatted((decimal)timer.ElapsedTicks * 1000m / (decimal)Stopwatch.Frequency, "F3");
			builder.AppendLiteral(" ms. Yield: ");
			builder.AppendFormatted((decimal)global.BestYield / 1000m);
			builder.AppendLiteral(". Sequence: ");
			builder.AppendFormatted(string.Join(", ", global.BestActions.Select((AutoGather.Actions.BaseAction a) => GetActionName(global, a))));
			builder.AppendLiteral(".");
		}
		log.Debug(builder);
		return global.BestActions;
	}

	private static string GetActionName(GlobalState global, AutoGather.Actions.BaseAction? action)
	{
		return ((global.PlayerJob != 17) ? action?.Names.Miner : action?.Names.Botanist) ?? "Gather";
	}

	private static async Task SolveForRegularNodes(State state)
	{
		bool isCrystal = state.Global.IsCrystal;
		SolverAction solverAction = (isCrystal ? state.Global.AvailableActions.FirstOrDefault((SolverAction x) => x.Action == AutoGather.Actions.GivingLand) : null);
		if (solverAction != null && solverAction.Check(state) && state.Integrity >= 4)
		{
			state.Global.BestActions.Add(solverAction.Action);
			return;
		}
		float givingCooldown = TheGivingLandCooldown;
		SolverAction bountiful = state.Global.AvailableActions.FirstOrDefault((SolverAction x) => x.Action == AutoGather.Actions.Bountiful);
		uint num = ((bountiful != null) ? ((uint)(state.Global.BountifulYield * 1000)) : 0u);
		SolverAction bounty = (isCrystal ? state.Global.AvailableActions.FirstOrDefault((SolverAction x) => x.Action == AutoGather.Actions.TwelvesBounty) : null);
		uint val = ((bounty != null) ? ((uint)(state.Global.BountyYield * 1000 * state.Integrity * 100) / (uint)AutoGather.Actions.TwelvesBounty.GpCost) : 0u);
		uint bestSimulatedYield = 0u;
		uint fillerYield = Math.Max(num, val);
		bool inTheDiadem = Diadem.IsInside;
		if (num < 3000 || bounty != null || inTheDiadem)
		{
			state.Global.AvailableActions.RemoveAll((SolverAction x) => x.Action == AutoGather.Actions.Bountiful || x.Action == AutoGather.Actions.GivingLand);
			state.Global.BaselineYield = (uint)((state.Yield * 1000 + state.BoonChance * 10 * state.BoonYield) * state.Integrity);
			bool isEnabled;
			if (state.Global.SpendGPOnBestNodesOnly)
			{
				ushort num2 = (ushort)state.Global.MaxGP;
				int num3 = 50 + (bounty?.Action?.GpCost ?? (bountiful?.Action?.GpCost).GetValueOrDefault());
				if (num2 > num3)
				{
					num2 -= (ushort)num3;
				}
				List<(string tag, State state)> tasks = new List<(string, State)>(4) { ("current", state) };
				if (!inTheDiadem)
				{
					tasks.Add(("integrity+2", new State
					{
						Global = state.Global with
						{
							MaxIntegrity = 6,
							InitialGP = num2,
							BaselineYield = (1000 + state.Global.BaseBoonChance * 10) * 6
						},
						BoonChance = (byte)state.Global.BaseBoonChance,
						BoonYield = 1,
						Integrity = 6,
						Yield = 1,
						Effects = EffectType.None,
						GP = num2
					}));
					tasks.Add(("yield+3", new State
					{
						Global = state.Global with
						{
							MaxIntegrity = 4,
							InitialGP = num2,
							BaselineYield = (4000 + state.Global.BaseBoonChance * 10) * 4
						},
						BoonChance = (byte)state.Global.BaseBoonChance,
						BoonYield = 1,
						Integrity = 4,
						Yield = 4,
						Effects = EffectType.None,
						GP = num2
					}));
					if (state.BoonChance != 0)
					{
						tasks.Add(("boon+100", new State
						{
							Global = state.Global with
							{
								MaxIntegrity = 4,
								InitialGP = num2,
								BaselineYield = 8000u
							},
							BoonChance = 100,
							BoonYield = 1,
							Integrity = 4,
							Yield = 1,
							Effects = EffectType.None,
							GP = num2
						}));
					}
				}
				else
				{
					tasks.Add(("integrity+5", new State
					{
						Global = state.Global with
						{
							MaxIntegrity = 10,
							InitialGP = num2,
							BaselineYield = (1000 + state.Global.BaseBoonChance * 10) * 10
						},
						BoonChance = (byte)state.Global.BaseBoonChance,
						BoonYield = 1,
						Integrity = 10,
						Yield = 1,
						Effects = EffectType.None,
						GP = num2
					}));
					tasks.Add(("yield+2", new State
					{
						Global = state.Global with
						{
							MaxIntegrity = 5,
							InitialGP = num2,
							BaselineYield = (3000 + state.Global.BaseBoonChance * 10) * 5
						},
						BoonChance = (byte)state.Global.BaseBoonChance,
						BoonYield = 1,
						Integrity = 5,
						Yield = 3,
						Effects = EffectType.None,
						GP = num2
					}));
				}
				await Task.WhenAll(tasks.Select<(string, State), Task>(((string tag, State state) t) => Task.Run(delegate
				{
					SolveInternal(t.state);
				})).ToList());
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(42, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Rotation solver: yield / 100gp ");
					builder.AppendFormatted(string.Join("; ", tasks.Select<(string, State), string>(((string tag, State state) t) => $"{t.tag}: {(decimal)t.state.Global.BestYield / 1000m}")));
					builder.AppendLiteral("; filler: ");
					builder.AppendFormatted((decimal)fillerYield / 1000m);
					builder.AppendLiteral(".");
				}
				logger.Debug(builder);
				bestSimulatedYield = (from t in tasks.Skip(1)
					select t.state.Global.BestYield).Max();
				state.Global.Iterations = tasks.Select<(string, State), ulong>(((string tag, State state) t) => t.state.Global.Iterations).Aggregate(0uL, (ulong sum, ulong next) => sum + next);
			}
			else
			{
				await Task.Run(delegate
				{
					SolveInternal(state);
				});
				Logger log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(51, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("Rotation solver: yield / 100gp current: ");
					builder2.AppendFormatted((decimal)state.Global.BestYield / 1000m);
					builder2.AppendLiteral("; filler: ");
					builder2.AppendFormatted((decimal)fillerYield / 1000m);
					builder2.AppendLiteral(".");
				}
				logger2.Debug(builder2);
			}
		}
		if (state.Global.BestActions.Count != 0 && state.Global.BestYield > fillerYield && state.Global.BestYield >= bestSimulatedYield * 90 / 100)
		{
			return;
		}
		int num4 = (((isCrystal || GatherBuddy.Config.AutoGatherConfig.UseGivingLandOnCooldown) && state.Global.PlayerLevel >= AutoGather.Actions.GivingLand.MinLevel && !inTheDiadem) ? (AutoGather.Actions.GivingLand.GpCost - Math.Max((int)((givingCooldown - 10f - (float)(state.Integrity * 2) - 2f) * (float)state.Global.GPRegenPerTick / 3f), 0)) : 0);
		if (fillerYield <= 1000 && state.Global.PlayerLevel >= AutoGather.Actions.Tidings.MinLevel)
		{
			num4 = Math.Max(num4, AutoGather.Actions.Tidings.GpCost);
		}
		int value = (int)((bestSimulatedYield > fillerYield) ? (state.Global.MaxGP - 50) : 0);
		num4 = Math.Clamp(num4, 0, (int)state.Global.MaxGP);
		value = Math.Clamp(value, 0, (int)state.Global.MaxGP);
		SolverAction solverAction2 = state.Global.AvailableActions.First((SolverAction a) => a.Action == null);
		checked
		{
			if (bounty != null && bounty.Check(state) && state.GP - bounty.Action.GpCost + state.Global.GPRegenPerHit * state.Integrity >= num4 && state.GP + state.Global.GPRegenPerHit * state.Integrity > value)
			{
				state.Global.UsedActions.Push(bounty.Action);
				state = bounty.Execute(state);
			}
			while (state.Integrity > 0)
			{
				if (bountiful != null && bounty == null && bountiful.Check(state) && state.GP - bountiful.Action.GpCost + state.Global.GPRegenPerHit >= num4 && state.GP + state.Global.GPRegenPerHit > value)
				{
					state.Global.UsedActions.Push(bountiful.Action);
					state = bountiful.Execute(state);
				}
				state.Global.UsedActions.Push(solverAction2.Action);
				state = solverAction2.Execute(state);
			}
			uint num5 = state.TotalYield - state.Global.BaselineYield;
			int num6 = state.Global.UsedActions.Sum((AutoGather.Actions.BaseAction a) => a?.GpCost ?? 0);
			uint bestYield = ((num6 != 0) ? ((uint)unchecked(checked(unchecked((long)num5) * 100L) / num6)) : 0u);
			state.Global.BestYield = bestYield;
			state.Global.BestGP = num6;
			state.Global.BestActions.Clear();
			state.Global.BestActions.AddRange(state.Global.UsedActions);
		}
	}

	private static uint CalculateBoonChance(uint glvl)
	{
		if (!Dalamud.Framework.IsInFrameworkUpdateThread)
		{
			GatherBuddy.Log.Error("BUG: RotationSolver.CalculateBoonChance is accessed from a worker thread.");
			return 0u;
		}
		ushort item = WorldData.IlvConvertTable[(int)glvl].BasePerception;
		if (item == 0)
		{
			return 0u;
		}
		uint num = (uint)Math.Min(150, 100 * DiscipleOfLand.Perception / item);
		switch (num)
		{
		default:
			return (num - 100) * 25 / 50 + 35;
		case 80u:
		case 81u:
		case 82u:
		case 83u:
		case 84u:
		case 85u:
		case 86u:
		case 87u:
		case 88u:
		case 89u:
		case 90u:
		case 91u:
		case 92u:
		case 93u:
		case 94u:
		case 95u:
		case 96u:
		case 97u:
		case 98u:
		case 99u:
			return (num - 80) * 20 / 20 + 15;
		case 70u:
		case 71u:
		case 72u:
		case 73u:
		case 74u:
		case 75u:
		case 76u:
		case 77u:
		case 78u:
		case 79u:
			return (num - 70) * 5 / 10 + 10;
		case 60u:
		case 61u:
		case 62u:
		case 63u:
		case 64u:
		case 65u:
		case 66u:
		case 67u:
		case 68u:
		case 69u:
			return (num - 60) * 10 / 10;
		case 0u:
		case 1u:
		case 2u:
		case 3u:
		case 4u:
		case 5u:
		case 6u:
		case 7u:
		case 8u:
		case 9u:
		case 10u:
		case 11u:
		case 12u:
		case 13u:
		case 14u:
		case 15u:
		case 16u:
		case 17u:
		case 18u:
		case 19u:
		case 20u:
		case 21u:
		case 22u:
		case 23u:
		case 24u:
		case 25u:
		case 26u:
		case 27u:
		case 28u:
		case 29u:
		case 30u:
		case 31u:
		case 32u:
		case 33u:
		case 34u:
		case 35u:
		case 36u:
		case 37u:
		case 38u:
		case 39u:
		case 40u:
		case 41u:
		case 42u:
		case 43u:
		case 44u:
		case 45u:
		case 46u:
		case 47u:
		case 48u:
		case 49u:
		case 50u:
		case 51u:
		case 52u:
		case 53u:
		case 54u:
		case 55u:
		case 56u:
		case 57u:
		case 58u:
		case 59u:
			return 0u;
		}
	}
}
