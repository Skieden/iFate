using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Statuses;
using Dalamud.Game.Gui.Toast;
using Dalamud.Game.Inventory;
using Dalamud.Game.NativeWrapper;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using ElliLib.Extensions;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GatherBuddy.AutoGather.AtkReaders;
using GatherBuddy.AutoGather.Collectables;
using GatherBuddy.AutoGather.Extensions;
using GatherBuddy.AutoGather.Helpers;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.AutoGather.Movement;
using GatherBuddy.AutoHookIntegration;
using GatherBuddy.Automation;
using GatherBuddy.Classes;
using GatherBuddy.CustomInfo;
using GatherBuddy.Data;
using GatherBuddy.Enums;
using GatherBuddy.Helpers;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using GatherBuddy.SeFunctions;
using GatherBuddy.Time;
using GatherBuddy.Utilities;
using Lumina.Data;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;
using Newtonsoft.Json.Linq;

namespace GatherBuddy.AutoGather;

public class AutoGather : IDisposable
{
	public static class Actions
	{
		public class FishingAction(uint actionId, int minLevel = 1, int gpCost = 0, uint[]? statusProvide = null)
		{
			[CompilerGenerated]
			private string _003CName_003Ek__BackingField;

			public uint ActionId => actionId;

			public int MinLevel => minLevel;

			public int GpCost => gpCost;

			public uint[]? StatusProvide => statusProvide;

			public string Name
			{
				get
				{
					//IL_002a: Unknown result type (might be due to invalid IL or missing references)
					//IL_002f: Unknown result type (might be due to invalid IL or missing references)
					//IL_0032: Unknown result type (might be due to invalid IL or missing references)
					//IL_0037: Unknown result type (might be due to invalid IL or missing references)
					string text = _003CName_003Ek__BackingField;
					if (text == null)
					{
						Action row = Dalamud.GameData.Excel.GetSheet<Action>((Language?)null, (string)null).GetRow(actionId);
						ReadOnlySeString name = ((Action)(ref row)).Name;
						text = (_003CName_003Ek__BackingField = ((ReadOnlySeString)(ref name)).ExtractText());
					}
					return text;
				}
			}
		}

		public enum EffectType
		{
			Other,
			Yield,
			BoonYield,
			CrystalsYield,
			GatherChance,
			BoonChance,
			Integrity
		}

		public record struct Pair<T>(T Botanist, T Miner)
		{
			public static implicit operator Pair<T>((T Botanist, T Miner) value)
			{
				return new Pair<T>(value.Botanist, value.Miner);
			}
		}

		public class BaseAction
		{
			private readonly Pair<Action> actions;

			private readonly Pair<uint> effects;

			private readonly Pair<string> names;

			public Pair<Action> Actions => actions;

			public Pair<string> Names => names;

			public Pair<uint> QuestIds
			{
				get
				{
					//IL_0006: Unknown result type (might be due to invalid IL or missing references)
					//IL_000b: Unknown result type (might be due to invalid IL or missing references)
					//IL_000e: Unknown result type (might be due to invalid IL or missing references)
					//IL_0013: Unknown result type (might be due to invalid IL or missing references)
					//IL_0021: Unknown result type (might be due to invalid IL or missing references)
					//IL_0026: Unknown result type (might be due to invalid IL or missing references)
					//IL_0029: Unknown result type (might be due to invalid IL or missing references)
					//IL_002e: Unknown result type (might be due to invalid IL or missing references)
					Action val = actions.Botanist;
					RowRef unlockLink = ((Action)(ref val)).UnlockLink;
					uint rowId = ((RowRef)(ref unlockLink)).RowId;
					val = actions.Miner;
					unlockLink = ((Action)(ref val)).UnlockLink;
					return (Botanist: rowId, Miner: ((RowRef)(ref unlockLink)).RowId);
				}
			}

			public uint ActionId
			{
				get
				{
					//IL_0006: Unknown result type (might be due to invalid IL or missing references)
					//IL_000b: Unknown result type (might be due to invalid IL or missing references)
					Action jobValue = GetJobValue(actions);
					return ((Action)(ref jobValue)).RowId;
				}
			}

			public uint QuestId
			{
				get
				{
					//IL_0006: Unknown result type (might be due to invalid IL or missing references)
					//IL_000b: Unknown result type (might be due to invalid IL or missing references)
					//IL_000e: Unknown result type (might be due to invalid IL or missing references)
					//IL_0013: Unknown result type (might be due to invalid IL or missing references)
					Action jobValue = GetJobValue(actions);
					RowRef unlockLink = ((Action)(ref jobValue)).UnlockLink;
					return ((RowRef)(ref unlockLink)).RowId;
				}
			}

			public uint EffectId => GetJobValue(effects);

			public int MinLevel
			{
				get
				{
					//IL_0006: Unknown result type (might be due to invalid IL or missing references)
					//IL_000b: Unknown result type (might be due to invalid IL or missing references)
					Action botanist = actions.Botanist;
					return ((Action)(ref botanist)).ClassJobLevel;
				}
			}

			public int GpCost
			{
				get
				{
					//IL_0006: Unknown result type (might be due to invalid IL or missing references)
					//IL_000b: Unknown result type (might be due to invalid IL or missing references)
					Action botanist = actions.Botanist;
					return ((Action)(ref botanist)).PrimaryCostValue;
				}
			}

			public EffectType EffectType { get; }

			public BaseAction(uint btnActionId, uint minActionId, uint btnEffectId = 0u, uint minEffectId = 0u, EffectType type = EffectType.Other)
			{
				//IL_001c: Unknown result type (might be due to invalid IL or missing references)
				//IL_0021: Unknown result type (might be due to invalid IL or missing references)
				//IL_0023: Unknown result type (might be due to invalid IL or missing references)
				//IL_0028: Unknown result type (might be due to invalid IL or missing references)
				//IL_002a: Unknown result type (might be due to invalid IL or missing references)
				//IL_002b: Unknown result type (might be due to invalid IL or missing references)
				//IL_0060: Unknown result type (might be due to invalid IL or missing references)
				//IL_0065: Unknown result type (might be due to invalid IL or missing references)
				//IL_0074: Unknown result type (might be due to invalid IL or missing references)
				//IL_0079: Unknown result type (might be due to invalid IL or missing references)
				ExcelSheet<Action> excelSheet = Dalamud.GameData.GetExcelSheet<Action>((ClientLanguage?)null, (string)null);
				Action row = excelSheet.GetRow(btnActionId);
				Action row2 = excelSheet.GetRow(minActionId);
				actions = (Botanist: row, Miner: row2);
				effects = (Botanist: btnEffectId, Miner: (minEffectId == 0) ? btnEffectId : minEffectId);
				EffectType = type;
				ReadOnlySeString name = ((Action)(ref row)).Name;
				string item = firstToUpper(((ReadOnlySeString)(ref name)).ExtractText());
				name = ((Action)(ref row2)).Name;
				names = (Botanist: item, Miner: firstToUpper(((ReadOnlySeString)(ref name)).ExtractText()));
				static string firstToUpper(string str)
				{
					ReadOnlySpan<char> readOnlySpan = new ReadOnlySpan<char>(char.ToUpper(str[0]));
					if (readOnlySpan[0] != str[0])
					{
						str = string.Concat(readOnlySpan, str.AsSpan(1));
					}
					return str;
				}
			}

			private static T GetJobValue<T>(Pair<T> pair)
			{
				return Player.Job switch
				{
					17u => pair.Botanist, 
					16u => pair.Miner, 
					_ => throw new InvalidOperationException("Invalid job selected"), 
				};
			}
		}

		public static readonly BaseAction Prospect = new BaseAction(210u, 227u, 217u, 225u);

		public static readonly BaseAction ArborCall = new BaseAction(211u, 228u);

		public static readonly BaseAction Sneak = new BaseAction(304u, 303u, 47u);

		public static readonly BaseAction TwelvesBounty = new BaseAction(282u, 280u, 825u, 0u, EffectType.CrystalsYield);

		public static readonly BaseAction Bountiful = new BaseAction(4087u, 4073u, 756u, 0u, EffectType.Yield);

		public static readonly BaseAction SolidAge = new BaseAction(215u, 232u, 2765u, 0u, EffectType.Integrity);

		public static readonly BaseAction Yield1 = new BaseAction(222u, 239u, 219u, 0u, EffectType.Yield);

		public static readonly BaseAction Yield2 = new BaseAction(224u, 241u, 219u, 0u, EffectType.Yield);

		public static readonly BaseAction Truth = new BaseAction(221u, 238u, 221u, 222u);

		public static readonly BaseAction Collect = new BaseAction(815u, 240u);

		public static readonly BaseAction Scour = new BaseAction(22186u, 22182u);

		public static readonly BaseAction Brazen = new BaseAction(22187u, 22183u);

		public static readonly BaseAction Meticulous = new BaseAction(22188u, 22184u);

		public static readonly BaseAction Scrutiny = new BaseAction(22189u, 22185u, 757u);

		public static readonly BaseAction Luck = new BaseAction(4095u, 4081u);

		public static readonly BaseAction BountifulII = new BaseAction(273u, 272u, 1286u, 0u, EffectType.Yield);

		public static readonly BaseAction GivingLand = new BaseAction(4590u, 4589u, 1802u, 0u, EffectType.CrystalsYield);

		public static readonly BaseAction Wise = new BaseAction(26522u, 26521u, 0u, 0u, EffectType.Integrity);

		public static readonly BaseAction Gift1 = new BaseAction(21178u, 21177u, 2666u, 0u, EffectType.BoonChance);

		public static readonly BaseAction Gift2 = new BaseAction(25590u, 25589u, 759u, 0u, EffectType.BoonChance);

		public static readonly BaseAction Tidings = new BaseAction(21204u, 21203u, 2667u, 0u, EffectType.BoonYield);

		public static readonly FishingAction Cast = new FishingAction(289u);

		public static readonly FishingAction Quit = new FishingAction(299u);

		public static readonly FishingAction Hook = new FishingAction(296u);

		public static readonly FishingAction Chum = new FishingAction(4104u, 5, 100, new uint[1] { 763u });

		public static readonly FishingAction Patience = new FishingAction(4102u, 15, 200, new uint[2] { 764u, 850u });

		public static readonly FishingAction PowerfulHookset = new FishingAction(4103u, 15, 50);

		public static readonly FishingAction PrecisionHookset = new FishingAction(4179u, 15, 50);

		public static readonly FishingAction ThaliaksFavor = new FishingAction(26804u, 15);

		public static readonly FishingAction Release = new FishingAction(300u, 22);

		public static readonly FishingAction Mooch = new FishingAction(297u, 25);

		public static readonly FishingAction Snagging = new FishingAction(4100u, 36, 0, new uint[1] { 761u });

		public static readonly FishingAction CollectorsGlove = new FishingAction(4101u, 50, 0, new uint[1] { 805u });

		public static readonly FishingAction FishEyes = new FishingAction(4105u, 57, 550, new uint[1] { 762u });

		public static readonly FishingAction PatienceII = new FishingAction(4106u, 60, 560, new uint[3] { 764u, 765u, 850u });

		public static readonly FishingAction MoochII = new FishingAction(268u, 63, 100);

		public static readonly FishingAction VeteranTrade = new FishingAction(7906u, 63, 200);

		public static readonly FishingAction DoubleHook = new FishingAction(269u, 65, 400);

		public static readonly FishingAction SurfaceSlap = new FishingAction(4595u, 71, 200, new uint[1] { 1803u });

		public static readonly FishingAction IdenticalCast = new FishingAction(4596u, 79, 350, new uint[1] { 1804u });

		public static readonly FishingAction BaitedBreath = new FishingAction(26871u, 75, 300);

		public static readonly FishingAction PrizeCatch = new FishingAction(26806u, 81, 200, new uint[1] { 2780u });

		public static readonly FishingAction TripleHook = new FishingAction(27523u, 90, 700);

		public static readonly FishingAction SparefulHand = new FishingAction(37045u, 91, 100);

		public static readonly FishingAction BigGameFishing = new FishingAction(37046u, 95, 0, new uint[1] { 3907u });

		public static readonly FishingAction AmbitiousLure = new FishingAction(37594u, 100, 10, new uint[1] { 3972u });

		public static readonly FishingAction ModestLure = new FishingAction(37595u, 100, 10, new uint[1] { 3973u });
	}

	private class CollectableRotation
	{
		private readonly bool shouldUseFullRotation;

		private readonly ConfigPreset config;

		private readonly Gatherable item;

		private readonly uint quantity;

		public CollectableRotation(ConfigPreset config, Gatherable item, uint quantity)
		{
			this.config = config;
			IPlayerCharacter? obj = Player.Object;
			shouldUseFullRotation = ((obj != null) ? new uint?(((ICharacter)obj).CurrentGp) : ((uint?)null)) >= config.CollectableActionsMinGP;
			this.item = item;
			this.quantity = quantity;
		}

		[GeneratedRegex("\\d+")]
		[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.7603")]
		private static Regex NumberRegex()
		{
			return _003CRegexGenerator_g_003EF26DD0CAF62D6E73D36746A1A38F883F75DF90E3A0D11825F7FF84BC6976BA8C4__NumberRegex_0.Instance;
		}

		public Actions.BaseAction GetNextAction(GatheringMasterpieceReader masterpieceReader)
		{
			IPlayerCharacter player = Player.Object ?? throw new InvalidOperationException("Player object is null");
			int num = (int)(quantity - item.GetTotalCount());
			if (num <= 0 && GatherBuddy.Config.AutoGatherConfig.AbandonNodes)
			{
				throw new NoGatherableItemsInNodeException();
			}
			NumberRegex();
			int collectabilityCurrent = masterpieceReader.CollectabilityCurrent;
			int integrityCurrent = masterpieceReader.IntegrityCurrent;
			int integrityMax = masterpieceReader.IntegrityMax;
			int scourGain = masterpieceReader.ScourGain;
			int meticulousGain = masterpieceReader.MeticulousGain;
			int brazenGainMax = masterpieceReader.BrazenGainMax;
			if (ShouldUseWise(integrityCurrent, integrityMax))
			{
				return Actions.Wise;
			}
			var (num2, num3) = GetCollectabilityScores(masterpieceReader);
			if (collectabilityCurrent >= num2)
			{
				if ((shouldUseFullRotation || config.CollectableAlwaysUseSolidAge) && ShouldSolidAgeCollectables(player, integrityCurrent, integrityMax, num))
				{
					return Actions.SolidAge;
				}
				return Actions.Collect;
			}
			if (integrityCurrent == 1 && collectabilityCurrent >= num3)
			{
				return Actions.Collect;
			}
			if (shouldUseFullRotation && NeedScrutiny(player, collectabilityCurrent, scourGain, meticulousGain, brazenGainMax, num2) && ShouldUseScrutiny(player))
			{
				return Actions.Scrutiny;
			}
			if (meticulousGain + collectabilityCurrent >= num2 && ShouldUseMeticulous(player))
			{
				return Actions.Meticulous;
			}
			if (Player.Status.Any((IStatus s) => s.StatusId == 3911) && ShouldUseBrazen(player))
			{
				return Actions.Brazen;
			}
			if (scourGain + collectabilityCurrent >= num2 && ShouldUseScour(player))
			{
				return Actions.Scour;
			}
			if (ShouldUseMeticulous(player))
			{
				return Actions.Meticulous;
			}
			if (Player.Status.Any((IStatus s) => s.StatusId == 2418) && ShouldUseBrazen(player))
			{
				return Actions.Brazen;
			}
			if (ShouldUseScour(player))
			{
				return Actions.Scour;
			}
			if (ShouldUseBrazen(player))
			{
				return Actions.Brazen;
			}
			throw new NoCollectableActionsException();
		}

		private (int targetScore, int minScore) GetCollectabilityScores(GatheringMasterpieceReader masterpieceReader)
		{
			//IL_00ab: Unknown result type (might be due to invalid IL or missing references)
			//IL_00b0: Unknown result type (might be due to invalid IL or missing references)
			if (config.CollectableManualScores)
			{
				return (targetScore: config.CollectableTagetScore, minScore: config.CollectableMinScore);
			}
			int num = ((masterpieceReader.HighThreshold > 0) ? masterpieceReader.HighThreshold : ((masterpieceReader.MidThreshold <= 0) ? masterpieceReader.LowThreshold : masterpieceReader.MidThreshold));
			int num2 = new int[3] { masterpieceReader.LowThreshold, masterpieceReader.MidThreshold, masterpieceReader.HighThreshold }.Where((int t) => t > 0).DefaultIfEmpty(1).Min();
			GatheringItem gatheringData = item.GatheringData;
			byte unknown = ((GatheringItem)(ref gatheringData)).Unknown3;
			bool isEnabled = (((uint)(unknown - 3) <= 1u || unknown == 6) ? true : false);
			if (isEnabled)
			{
				num2 = num;
			}
			Logger log = GatherBuddy.Log;
			Logger.VerboseInterpolatedStringHandler builder = new Logger.VerboseInterpolatedStringHandler(62, 3, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Using target collectability ");
				builder.AppendFormatted(num);
				builder.AppendLiteral(" and minimum collectability ");
				builder.AppendFormatted(num2);
				builder.AppendLiteral(" for ");
				builder.AppendFormatted(item.Name);
				builder.AppendLiteral(".");
			}
			log.Verbose(builder);
			return (targetScore: num, minScore: num2);
		}

		private bool NeedScrutiny(IPlayerCharacter player, int collectability, int scourColl, int meticulousColl, int brazenColl, int targetScore)
		{
			if (scourColl + collectability >= targetScore && ShouldUseScour(player))
			{
				return false;
			}
			if (meticulousColl + collectability >= targetScore && ShouldUseMeticulous(player))
			{
				return false;
			}
			if (brazenColl + collectability >= targetScore && ShouldUseBrazen(player))
			{
				return false;
			}
			return true;
		}

		private bool ShouldUseMeticulous(IPlayerCharacter player)
		{
			if (((ICharacter)player).Level < Actions.Meticulous.MinLevel)
			{
				return false;
			}
			if (((ICharacter)player).CurrentGp < Actions.Meticulous.GpCost)
			{
				return false;
			}
			if (config.ChooseBestActionsAutomatically)
			{
				return true;
			}
			if (((ICharacter)player).CurrentGp < config.CollectableActions.Meticulous.MinGP || ((ICharacter)player).CurrentGp > config.CollectableActions.Meticulous.MaxGP)
			{
				return false;
			}
			return config.CollectableActions.Meticulous.Enabled;
		}

		private bool ShouldUseScour(IPlayerCharacter player)
		{
			if (((ICharacter)player).Level < Actions.Brazen.MinLevel)
			{
				return false;
			}
			if (((ICharacter)player).CurrentGp < Actions.Brazen.GpCost)
			{
				return false;
			}
			if (config.ChooseBestActionsAutomatically)
			{
				return true;
			}
			if (((ICharacter)player).CurrentGp < config.CollectableActions.Scour.MinGP || ((ICharacter)player).CurrentGp > config.CollectableActions.Scour.MaxGP)
			{
				return false;
			}
			return config.CollectableActions.Scour.Enabled;
		}

		private bool ShouldUseBrazen(IPlayerCharacter player)
		{
			if (((ICharacter)player).Level < Actions.Meticulous.MinLevel)
			{
				return false;
			}
			if (((ICharacter)player).CurrentGp < Actions.Meticulous.GpCost)
			{
				return false;
			}
			if (config.ChooseBestActionsAutomatically)
			{
				return true;
			}
			if (((ICharacter)player).CurrentGp < config.CollectableActions.Brazen.MinGP || ((ICharacter)player).CurrentGp > config.CollectableActions.Brazen.MaxGP)
			{
				return false;
			}
			return config.CollectableActions.Brazen.Enabled;
		}

		private bool ShouldUseScrutiny(IPlayerCharacter player)
		{
			if (((ICharacter)player).Level < Actions.Scrutiny.MinLevel)
			{
				return false;
			}
			if (((ICharacter)player).CurrentGp < Actions.Scrutiny.GpCost)
			{
				return false;
			}
			if (Player.Status.Any((IStatus s) => s.StatusId == Actions.Scrutiny.EffectId))
			{
				return false;
			}
			if (config.ChooseBestActionsAutomatically)
			{
				return true;
			}
			if (((ICharacter)player).CurrentGp < config.CollectableActions.Scrutiny.MinGP || ((ICharacter)player).CurrentGp > config.CollectableActions.Scrutiny.MaxGP)
			{
				return false;
			}
			return config.CollectableActions.Scrutiny.Enabled;
		}

		private bool ShouldSolidAgeCollectables(IPlayerCharacter player, int integrity, int maxIntegrity, int itemsLeft)
		{
			if (integrity > Math.Min(2, maxIntegrity - 1))
			{
				return false;
			}
			if (itemsLeft <= integrity)
			{
				return false;
			}
			if (((ICharacter)player).Level < Actions.SolidAge.MinLevel)
			{
				return false;
			}
			if (((ICharacter)player).CurrentGp < Actions.SolidAge.GpCost)
			{
				return false;
			}
			if (Player.Status.Any((IStatus s) => s.StatusId == Actions.SolidAge.EffectId))
			{
				return false;
			}
			if (config.ChooseBestActionsAutomatically)
			{
				return true;
			}
			if (((ICharacter)player).CurrentGp < config.CollectableActions.SolidAge.MinGP || ((ICharacter)player).CurrentGp > config.CollectableActions.SolidAge.MaxGP)
			{
				return false;
			}
			return config.CollectableActions.SolidAge.Enabled;
		}
	}

	private class NoGatherableItemsInNodeException : Exception
	{
	}

	private class NoCollectableActionsException : Exception
	{
	}

	private enum PathfindingStage
	{
		InitialCombinedPathfinding,
		FallbackDirectPathfinding,
		RetryCombinedPathfinding,
		Done
	}

	public FishingState LastState;

	private GatherTarget? _currentAutoHookTarget;

	private string? _currentAutoHookPresetName;

	private string? _currentAutoHookTargetPresetName;

	private bool _isCurrentPresetUserOwned;

	private CollectableRotation? CurrentCollectableRotation;

	public static readonly Item[] PossibleCordials = ((IEnumerable<Item>)Dalamud.GameData.GetExcelSheet<Item>((ClientLanguage?)null, (string)null))?.Where(IsItemCordial).ToArray() ?? Array.Empty<Item>();

	public static readonly Item[] PossibleFoods = ((IEnumerable<Item>)Dalamud.GameData.GetExcelSheet<Item>((ClientLanguage?)null, (string)null))?.Where(IsItemDoLFood).ToArray() ?? Array.Empty<Item>();

	public static readonly Item[] PossiblePotions = ((IEnumerable<Item>)Dalamud.GameData.GetExcelSheet<Item>((ClientLanguage?)null, (string)null))?.Where(IsItemDoLPotion).ToArray() ?? Array.Empty<Item>();

	public static readonly Item[] PossibleManuals = ((IEnumerable<Item>)Dalamud.GameData.GetExcelSheet<Item>((ClientLanguage?)null, (string)null))?.Where(IsItemDoLManual).ToArray() ?? Array.Empty<Item>();

	private static readonly Dictionary<uint, uint> SquadronManualItemIdBuffId = new Dictionary<uint, uint>
	{
		{ 14949u, 1081u },
		{ 14951u, 1083u },
		{ 14952u, 1084u },
		{ 14953u, 1085u },
		{ 41707u, 1084u }
	};

	public static readonly Item[] PossibleSquadronManuals = ((IEnumerable<Item>)Dalamud.GameData.GetExcelSheet<Item>((ClientLanguage?)null, (string)null))?.Where(IsItemDoLSquadronManual).ToArray() ?? Array.Empty<Item>();

	private static readonly Dictionary<uint, uint> SquadronPassItemIdBuffId = new Dictionary<uint, uint> { { 14954u, 1061u } };

	public static readonly Item[] PossibleSquadronPasses = ((IEnumerable<Item>)Dalamud.GameData.GetExcelSheet<Item>((ClientLanguage?)null, (string)null))?.Where(IsItemDoLSquadronPass).ToArray() ?? Array.Empty<Item>();

	private GatherTarget? _currentGatherTarget;

	private volatile bool _fishDetectedPlayer;

	private volatile bool _fishWaryDetected;

	private volatile bool _processingFishingToast;

	private int _consecutiveAmissCount;

	private DateTime _stuckAtSpotStartTime = DateTime.MinValue;

	private DateTime _lastJiggleTime = DateTime.MinValue;

	private readonly Dictionary<GatherTarget, int> _jiggleAttempts = new Dictionary<GatherTarget, int>();

	private readonly Dictionary<GatherTarget, DateTime> _fishingSpotArrivalTime = new Dictionary<GatherTarget, DateTime>();

	private const uint FishWaryMessageId = 5517u;

	private const uint FishAmissMessageId = 3516u;

	private ExcelSheet<LogMessage>? _cachedLogMessages;

	private readonly GatherBuddy _plugin;

	private readonly SoundHelper _soundHelper;

	private readonly AdvancedUnstuck _advancedUnstuck;

	private readonly ActiveItemList _activeItemList;

	private readonly Diadem _diadem;

	public Reflection.ArtisanExporter ArtisanExporter;

	[CompilerGenerated]
	private bool _003CWaiting_003Ek__BackingField;

	private bool _diademQueuingInProgress;

	private bool _homeWorldWarning;

	private bool _autoRetainerMultiModeEnabled;

	private string? _originalCharacterNameWorld;

	private bool _autoRetainerWasEnabledBeforeDiadem;

	public readonly Dictionary<GatherTarget, (Vector3 Position, Angle Rotation, DateTime Expiration)> FishingSpotData = new Dictionary<GatherTarget, (Vector3, Angle, DateTime)>();

	private readonly Dictionary<Vector3, DateTime> _fishingSpotDismountAttempts = new Dictionary<Vector3, DateTime>();

	private const int AetherGaugeOffset = 616;

	private const int AetherGaugeReadyThreshold = 200;

	private const float AetherTargetScanRadius = 25f;

	private const uint AethercannonActionId = 19700u;

	private DateTime _lastAetherTarget = DateTime.MinValue;

	private readonly TimeSpan _aetherDebounce = TimeSpan.FromSeconds(2L);

	private static readonly uint[] FishingBuffIds = new uint[11]
	{
		850u, 1803u, 1804u, 2779u, 2780u, 568u, 763u, 762u, 3907u, 3972u,
		3973u
	};

	private static readonly List<string> CollectablePatterns;

	private DateTime _lastRepairTime = DateTime.MinValue;

	private (Task<List<Vector3>>? task, CancellationTokenSource? cts, Vector3 destination, bool flying, bool mountingUp, bool direct, bool offset, PathfindingStage stage, long lastTry, int landWP) _navState;

	private DateTime _gatheringWindowReaderLastUpdate = DateTime.MinValue;

	private DateTime _masterpieceReaderLastUpdate = DateTime.MinValue;

	[CompilerGenerated]
	private GatheringReader? _003CGatheringWindowReader_003Ek__BackingField;

	[CompilerGenerated]
	private GatheringMasterpieceReader? _003CMasterpieceReader_003Ek__BackingField;

	public int LastCollectability;

	public int LastIntegrity;

	private bool LuckUsed;

	private bool WentHome;

	public readonly HashSet<Vector3> FarNodesSeenSoFar = new HashSet<Vector3>(8);

	public readonly List<uint> VisitedNodes = new List<uint>(4);

	public const float NodeVisibilityDistance = 50f;

	private int _diademPathIndex = -1;

	private uint _lastTerritory;

	public readonly Dictionary<uint, int> SpearfishingSessionCatches = new Dictionary<uint, int>();

	private readonly Dictionary<uint, int> _spearfishingInventorySnapshot = new Dictionary<uint, int>();

	private readonly Dictionary<uint, bool> _spawnRequirementsMetCache = new Dictionary<uint, bool>();

	private DateTime _lastAutoHookSetupTime = DateTime.MinValue;

	private bool _autoHookSetupComplete;

	private bool _wasGatheringSpearfish;

	private bool _wasAtShadowNode;

	private IEnumerator<Actions.BaseAction?>? ActionSequence;

	private long _lastNodeInteractionTime;

	public unsafe bool IsCordialOnCooldown
	{
		get
		{
			RecastDetail* recastGroupDetail = ((ActionManager)ActionManager.Instance()).GetRecastGroupDetail(68);
			return ((RecastDetail)recastGroupDetail).Total - ((RecastDetail)recastGroupDetail).Elapsed > 0f;
		}
	}

	public bool IsManualBuffUp => Player.Status.Any((IStatus s) => s.StatusId == 46);

	public global::GatherBuddy.Classes.Fish? LastCaughtFish { get; private set; }

	public global::GatherBuddy.Classes.Fish? PreviouslyCaughtFish { get; private set; }

	public TaskManager TaskManager { get; }

	private bool _enabled { get; set; }

	public bool Waiting
	{
		[CompilerGenerated]
		get
		{
			return _003CWaiting_003Ek__BackingField;
		}
		private set
		{
			_003CWaiting_003Ek__BackingField = value;
		}
	}

	public bool Enabled
	{
		get
		{
			return _enabled;
		}
		set
		{
			//IL_00e7: Unknown result type (might be due to invalid IL or missing references)
			//IL_00f1: Expected O, but got Unknown
			if (_enabled == value)
			{
				return;
			}
			if (!value)
			{
				AutoStatus = "Idle...";
				TaskManager.Abort();
				YesAlready.Unlock();
				_activeItemList.Reset();
				Waiting = false;
				ActionSequence = null;
				CurrentCollectableRotation = null;
				CleanupAutoHook();
				StopNavigation();
				_homeWorldWarning = false;
				_diademQueuingInProgress = false;
				FarNodesSeenSoFar.Clear();
				VisitedNodes.Clear();
				_lastAetherTarget = DateTime.MinValue;
				_diademPathIndex = -1;
				_fishDetectedPlayer = false;
				_fishWaryDetected = false;
				_processingFishingToast = false;
				_consecutiveAmissCount = 0;
				_stuckAtSpotStartTime = DateTime.MinValue;
				_lastJiggleTime = DateTime.MinValue;
				_jiggleAttempts.Clear();
				_fishingSpotArrivalTime.Clear();
				Dalamud.ToastGui.ErrorToast -= new OnErrorToastDelegate(HandleNodeInteractionErrorToast);
				ClearSpearfishingSessionData();
				if (_autoRetainerMultiModeEnabled && AutoRetainer.IsEnabled)
				{
					try
					{
						AutoRetainer.DisableAllFunctions?.Invoke();
						_autoRetainerMultiModeEnabled = false;
						_originalCharacterNameWorld = null;
						GatherBuddy.Log.Debug("Disabled AutoRetainer MultiMode on AutoGather shutdown");
					}
					catch (Exception ex)
					{
						Logger log = GatherBuddy.Log;
						bool isEnabled;
						Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(42, 1, log, out isEnabled);
						if (isEnabled)
						{
							builder.AppendLiteral("Failed to disable AutoRetainer MultiMode: ");
							builder.AppendFormatted(ex.Message);
						}
						log.Error(builder);
					}
				}
				CollectableManager collectableManager = GatherBuddy.CollectableManager;
				if (collectableManager != null && collectableManager.IsRunning)
				{
					GatherBuddy.Log.Debug("[AutoGather] Stopping collectable turn-in (user disabled AutoGather)");
					GatherBuddy.CollectableManager?.Stop();
				}
			}
			else
			{
				if (!ValidateActiveItemsPerception())
				{
					return;
				}
				WentHome = true;
				if (AutoHook.Enabled)
				{
					AutoHook.SetPluginState(obj: false);
					AutoHook.SetAutoStartFishing?.Invoke(obj: false);
				}
				YesAlready.Lock();
				DisableQuickGathering();
			}
			_enabled = value;
			_plugin.Ipc.AutoGatherEnabledChanged(value);
		}
	}

	private unsafe int SpiritbondMax
	{
		get
		{
			if (!GatherBuddy.Config.AutoGatherConfig.DoMaterialize)
			{
				return 0;
			}
			InventoryContainer* inventoryContainer = ((InventoryManager)InventoryManager.Instance()).GetInventoryContainer((InventoryType)1000);
			int num = 0;
			for (int i = 0; i < ((InventoryContainer)inventoryContainer).Size; i++)
			{
				InventoryItem* inventorySlot = ((InventoryContainer)inventoryContainer).GetInventorySlot(i);
				if (inventorySlot != null && ((InventoryItem)inventorySlot).ItemId != 0 && ((InventoryItem)inventorySlot).SpiritbondOrCollectability == 10000)
				{
					num++;
				}
			}
			return num;
		}
	}

	public bool IsPathing
	{
		get
		{
			if (GatherBuddy.Config.AutoGatherConfig.UseNavigation)
			{
				return VNavmesh.Path.IsRunning();
			}
			return false;
		}
	}

	public bool IsPathGenerating => _navState.task != null;

	public bool NavReady
	{
		get
		{
			if (GatherBuddy.Config.AutoGatherConfig.UseNavigation)
			{
				return VNavmesh.Nav.IsReady();
			}
			return false;
		}
	}

	public bool IsGathering
	{
		get
		{
			if (!Dalamud.Conditions[(ConditionFlag)6])
			{
				return Dalamud.Conditions[(ConditionFlag)42];
			}
			return true;
		}
	}

	public bool IsFishing => Dalamud.Conditions[(ConditionFlag)43];

	public Vector3 CurrentDestination => _navState.destination;

	public bool LureSuccess { get; private set; }

	public unsafe GatheringReader? GatheringWindowReader
	{
		get
		{
			DateTime lastUpdate = Dalamud.Framework.LastUpdate;
			if (_gatheringWindowReaderLastUpdate != lastUpdate)
			{
				_gatheringWindowReaderLastUpdate = lastUpdate;
				_003CGatheringWindowReader_003Ek__BackingField = null;
			}
			AtkUnitBase* addon;
			return _003CGatheringWindowReader_003Ek__BackingField ?? (_003CGatheringWindowReader_003Ek__BackingField = (GenericHelpers.TryGetAddonByName("Gathering", out addon) ? new GatheringReader(addon) : null));
		}
	}

	public unsafe GatheringMasterpieceReader? MasterpieceReader
	{
		get
		{
			DateTime lastUpdate = Dalamud.Framework.LastUpdate;
			if (_masterpieceReaderLastUpdate != lastUpdate)
			{
				_masterpieceReaderLastUpdate = lastUpdate;
				_003CMasterpieceReader_003Ek__BackingField = null;
			}
			AtkUnitBase* addon;
			return _003CMasterpieceReader_003Ek__BackingField ?? (_003CMasterpieceReader_003Ek__BackingField = (GenericHelpers.TryGetAddonByName("GatheringMasterpiece", out addon) ? new GatheringMasterpieceReader(addon) : null));
		}
	}

	public static IReadOnlyList<InventoryType> InventoryTypes { get; }

	public GatheringType JobAsGatheringType => Player.Job switch
	{
		16u => GatheringType.Miner, 
		17u => GatheringType.Botanist, 
		18u => GatheringType.Fisher, 
		_ => GatheringType.Unknown, 
	};

	public bool ShouldUseFlag => !GatherBuddy.Config.AutoGatherConfig.DisableFlagPathing;

	public unsafe Vector2? TimedNodePosition
	{
		get
		{
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			//IL_001d: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Unknown result type (might be due to invalid IL or missing references)
			//IL_002a: Unknown result type (might be due to invalid IL or missing references)
			//IL_002b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0037: Unknown result type (might be due to invalid IL or missing references)
			//IL_0038: Unknown result type (might be due to invalid IL or missing references)
			//IL_0049: Unknown result type (might be due to invalid IL or missing references)
			//IL_004a: Unknown result type (might be due to invalid IL or missing references)
			Span<MiniMapGatheringMarker> miniMapGatheringMarkers = ((AgentMap)AgentMap.Instance()).MiniMapGatheringMarkers;
			for (int i = 0; i < miniMapGatheringMarkers.Length; i++)
			{
				MiniMapGatheringMarker val = miniMapGatheringMarkers[i];
				if (val.MapMarker.X != 0 && val.MapMarker.Y != 0)
				{
					return new Vector2((float)val.MapMarker.X / 16f, (float)val.MapMarker.Y / 16f);
				}
			}
			return null;
		}
	}

	public string AutoStatus { get; private set; } = "Idle";

	internal IEnumerable<GatherTarget> ItemsToGather => _activeItemList;

	internal ReadOnlyDictionary<GatheringNode, TimeInterval> DebugVisitedTimedLocations => _activeItemList.DebugVisitedTimedLocations;

	public unsafe static AddonGathering* GatheringAddon => GetAddon<AddonGathering>("Gathering");

	public unsafe static AddonGatheringMasterpiece* MasterpieceAddon => GetAddon<AddonGatheringMasterpiece>("GatheringMasterpiece");

	public unsafe static AddonMaterializeDialog* MaterializeAddon => GetAddon<AddonMaterializeDialog>("Materialize");

	public unsafe static AddonSelectYesno* SelectYesnoAddon => GetAddon<AddonSelectYesno>("SelectYesno");

	public unsafe static AtkUnitBase* PurifyItemSelectorAddon => GetAddon<AtkUnitBase>("PurifyItemSelector");

	public unsafe static AtkUnitBase* PurifyResultAddon => GetAddon<AtkUnitBase>("PurifyResult");

	public unsafe static AddonRepair* RepairAddon => GetAddon<AddonRepair>("Repair");

	public IEnumerable<IGatherable> ItemsToGatherInZone => from i in _activeItemList
		where i.Node?.Territory.Id == Dalamud.ClientState.TerritoryType
		where LocationMatchesJob(i.Location)
		select i.Item;

	public bool CanAct
	{
		get
		{
			if (Dalamud.Objects.LocalPlayer == null)
			{
				return false;
			}
			if (Dalamud.Conditions[(ConditionFlag)45] || Dalamud.Conditions[(ConditionFlag)51] || Dalamud.Conditions[(ConditionFlag)32] || Dalamud.Conditions[(ConditionFlag)50] || Dalamud.Conditions[(ConditionFlag)70] || Dalamud.Conditions[(ConditionFlag)27] || Dalamud.Conditions[(ConditionFlag)87] || Dalamud.Conditions[(ConditionFlag)48] || Dalamud.Conditions[(ConditionFlag)61] || Dalamud.Conditions[(ConditionFlag)53] || Dalamud.Conditions[(ConditionFlag)25] || Dalamud.Conditions[(ConditionFlag)39] || Dalamud.Conditions[(ConditionFlag)2] || Dalamud.Conditions[(ConditionFlag)42] || Dalamud.Conditions[(ConditionFlag)57] || (Dalamud.Conditions[85] && !Dalamud.Conditions[(ConditionFlag)6]) || ((IGameObject)Dalamud.Objects.LocalPlayer).IsDead || Player.IsAnimationLocked)
			{
				return false;
			}
			return true;
		}
	}

	private static bool HasGivingLandBuff
	{
		get
		{
			IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
			if (localPlayer == null)
			{
				return false;
			}
			return ((IEnumerable<IStatus>)((IBattleChara)localPlayer).StatusList).Any((IStatus s) => s.StatusId == 1802);
		}
	}

	public unsafe static bool IsGivingLandOffCooldown => ((ActionManager)ActionManager.Instance()).IsActionOffCooldown((ActionType)1, Actions.GivingLand.ActionId);

	private unsafe static uint FreeInventorySlots => ((InventoryManager)InventoryManager.Instance()).GetEmptySlotsInBag();

	public static TimeStamp AdjustedServerTime => GatherBuddy.Time.ServerTime.AddSeconds(GatherBuddy.Config.AutoGatherConfig.TimedNodePrecog);

	public bool ShouldUseLuck(Gatherable? gatherable)
	{
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		if (gatherable == null)
		{
			return false;
		}
		if (LuckUsed || GatheringWindowReader.HasUnhidden)
		{
			return false;
		}
		GatheringItem gatheringData = gatherable.GatheringData;
		if (!((GatheringItem)(ref gatheringData)).IsHidden && !gatherable.IsTreasureMap)
		{
			return false;
		}
		return true;
	}

	public bool ShouldUseBountiful(ItemSlot slot, ConfigPreset.GatheringActionsRec config)
	{
		if (!CheckConditions(Actions.Bountiful, config.Bountiful, slot.Item, slot))
		{
			return false;
		}
		if (Player.Status.Any((IStatus s) => s.StatusId == Actions.BountifulII.EffectId))
		{
			return false;
		}
		if (CalculateBountifulBonus(slot.Item) < config.Bountiful.MinYieldBonus)
		{
			return false;
		}
		return true;
	}

	public bool ShouldUseKingII(ItemSlot slot, ConfigPreset.GatheringActionsRec config)
	{
		if (!CheckConditions(Actions.Yield2, config.Yield2, slot.Item, slot))
		{
			return false;
		}
		return true;
	}

	public bool ShouldUseKingI(ItemSlot slot, ConfigPreset.GatheringActionsRec config)
	{
		if (!CheckConditions(Actions.Yield1, config.Yield1, slot.Item, slot))
		{
			return false;
		}
		return true;
	}

	private bool ShouldUseGivingLand(ItemSlot slot, ConfigPreset config)
	{
		if (!CheckConditions(Actions.GivingLand, config.GatherableActions.GivingLand, slot.Item, slot, config.ChooseBestActionsAutomatically))
		{
			return false;
		}
		if (!IsGivingLandOffCooldown)
		{
			return false;
		}
		if (slot.Item.GetInventoryCount() > 9994 - slot.Yield)
		{
			return false;
		}
		return true;
	}

	private bool ShouldUseTwelvesBounty(ItemSlot slot, ConfigPreset.GatheringActionsRec config)
	{
		if (!CheckConditions(Actions.TwelvesBounty, config.TwelvesBounty, slot.Item, slot))
		{
			return false;
		}
		if (slot.Item.GetInventoryCount() > 9996 - slot.Yield)
		{
			return false;
		}
		return true;
	}

	private bool ShouldUseGift1(ItemSlot slot, ConfigPreset.GatheringActionsRec config)
	{
		if (!CheckConditions(Actions.Gift1, config.Gift1, slot.Item, slot))
		{
			return false;
		}
		return true;
	}

	private bool ShouldUseGift2(ItemSlot slot, ConfigPreset.GatheringActionsRec config)
	{
		if (!CheckConditions(Actions.Gift2, config.Gift2, slot.Item, slot))
		{
			return false;
		}
		return true;
	}

	private bool ShouldUseTiding(ItemSlot slot, ConfigPreset.GatheringActionsRec config)
	{
		if (!CheckConditions(Actions.Tidings, config.Tidings, slot.Item, slot))
		{
			return false;
		}
		return true;
	}

	private unsafe void DoActionTasks(GatherTarget target)
	{
		GatheringMasterpieceReader? masterpieceReader = MasterpieceReader;
		if (masterpieceReader != null && masterpieceReader.IsValid)
		{
			if (CurrentCollectableRotation == null)
			{
				CloseGatheringAddons(closeGathering: false);
			}
			else
			{
				DoCollectibles();
			}
			return;
		}
		CurrentCollectableRotation = null;
		if (GatheringAddon != null && GatheringWindowReader != null)
		{
			DoGatherWindowActions(target);
		}
	}

	private void DoFishingTasks(GatherTarget target)
	{
		if (TryUseFoodAndMedicine())
		{
			return;
		}
		if (SpiritbondMax > 0)
		{
			if (GatherBuddy.Config.AutoGatherConfig.DeferMateriaExtractionDuringFishingBuffs && (IsFishing || HasActiveFishingBuff()))
			{
				return;
			}
			if (IsGathering || IsFishing)
			{
				if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
				{
					AutoHook.SetPluginState?.Invoke(obj: false);
					AutoHook.SetAutoStartFishing?.Invoke(obj: false);
				}
				QueueQuitFishingTasks();
				return;
			}
			if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
			{
				AutoHook.SetPluginState?.Invoke(obj: false);
				AutoHook.SetAutoStartFishing?.Invoke(obj: false);
			}
			DoMateriaExtraction();
			TaskManager.Enqueue(delegate
			{
				if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
				{
					AutoHook.SetPluginState?.Invoke(obj: true);
					AutoHook.SetAutoStartFishing?.Invoke(obj: true);
				}
			});
		}
		else if (FreeInventorySlots < 20 && HasReducibleItems())
		{
			if (GatherBuddy.Config.AutoGatherConfig.DeferReductionDuringFishingBuffs && (IsFishing || HasActiveFishingBuff()))
			{
				return;
			}
			if (IsFishing || IsGathering)
			{
				QueueQuitFishingTasks();
				return;
			}
			if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
			{
				TaskManager.Enqueue(delegate
				{
					AutoHook.SetPluginState?.Invoke(obj: false);
					AutoHook.SetAutoStartFishing?.Invoke(obj: false);
				});
			}
			ReduceItems(reduceAll: true, delegate
			{
				if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
				{
					AutoHook.SetPluginState?.Invoke(obj: true);
					AutoHook.SetAutoStartFishing?.Invoke(obj: true);
				}
			});
		}
		else if (!RepairIfNeededForFishing())
		{
			FishingState fishingState = GatherBuddy.EventFramework.FishingState;
			ConfigPreset config = MatchConfigPreset(target.Fish);
			if ((!GatherBuddy.Config.AutoGatherConfig.UseAutoHook || !AutoHook.Enabled) && DoUseConsumablesWithoutCastTime(config, skipThrottle: true))
			{
				TaskManager.DelayNext(1000);
			}
			else if (Throttler.Throttle("GBR Fishing") && (fishingState == FishingState.None || fishingState == FishingState.PoleReady))
			{
				HandleReady(target, config);
			}
		}
	}

	private void HandleReady(GatherTarget target, ConfigPreset config)
	{
		//IL_010f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		LureSuccess = false;
		SetupAutoHookForFishing(target);
		if (!GatherBuddy.Config.AutoGatherConfig.UseAutoHook || !AutoHook.Enabled)
		{
			return;
		}
		bool flag = Player.Status.Any((IStatus s) => s.StatusId == 761);
		global::GatherBuddy.Classes.Fish? fish = target.Fish;
		bool flag2 = fish != null && fish.Snagging == Snagging.Required;
		bool isEnabled;
		if (flag2 && !flag)
		{
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(35, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[AutoGather] Enabling Snagging for ");
				builder.AppendFormatted(target.Fish.Name[GatherBuddy.Language]);
			}
			logger.Debug(builder);
			EnqueueActionWithDelay(delegate
			{
				UseAction(Actions.Snagging);
			});
			return;
		}
		if (!flag2 && flag)
		{
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(36, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[AutoGather] Disabling Snagging for ");
				builder2.AppendFormatted(target.Fish.Name[GatherBuddy.Language]);
			}
			logger2.Debug(builder2);
			EnqueueActionWithDelay(delegate
			{
				UseAction(Actions.Snagging);
			});
			return;
		}
		Func<bool> getAutoStartFishing = AutoHook.GetAutoStartFishing;
		if (getAutoStartFishing == null || !getAutoStartFishing())
		{
			return;
		}
		TaskManager.DelayNext(5000);
		TaskManager.Enqueue(delegate
		{
			if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
			{
				Func<bool> getAutoStartFishing2 = AutoHook.GetAutoStartFishing;
				if (getAutoStartFishing2 != null && getAutoStartFishing2())
				{
					AutoHook.SetAutoStartFishing?.Invoke(obj: false);
				}
			}
		});
	}

	private bool NeedsIdenticalCast(GatherTarget target)
	{
		if (target.Fish == null)
		{
			return false;
		}
		if (LastCaughtFish == null)
		{
			return false;
		}
		if (PreviouslyCaughtFish == LastCaughtFish)
		{
			return false;
		}
		if (LastCaughtFish.FishId == target.Fish.FishId && Player.Status.All((IStatus s) => !((ReadOnlySpan<uint>)Actions.IdenticalCast.StatusProvide).Contains(s.StatusId)))
		{
			return true;
		}
		return false;
	}

	private bool NeedsSurfaceSlap(GatherTarget target)
	{
		if (target.Fish == null)
		{
			return false;
		}
		if (LastCaughtFish == null)
		{
			return false;
		}
		if (PreviouslyCaughtFish == LastCaughtFish)
		{
			return false;
		}
		if (LastCaughtFish.FishId != target.Fish.FishId && Player.Status.All((IStatus s) => !((ReadOnlySpan<uint>)Actions.SurfaceSlap.StatusProvide).Contains(s.StatusId)))
		{
			return true;
		}
		return false;
	}

	private bool HasPatienceStatus()
	{
		Actions.FishingAction correctPatienceAction = GetCorrectPatienceAction();
		if (correctPatienceAction == null)
		{
			return true;
		}
		uint[] statuses = correctPatienceAction.StatusProvide;
		return Player.Status.Any((IStatus s) => ((ReadOnlySpan<uint>)statuses).Contains(s.StatusId));
	}

	private Actions.FishingAction? GetCorrectPatienceAction()
	{
		if (Player.Level >= Actions.PatienceII.MinLevel)
		{
			return Actions.PatienceII;
		}
		if (Player.Level >= Actions.Patience.MinLevel)
		{
			return Actions.Patience;
		}
		return null;
	}

	private void DoGatherWindowActions(GatherTarget target)
	{
		if (GatheringWindowReader == null)
		{
			return;
		}
		if (LastIntegrity > 0 && GatheringWindowReader.IntegrityRemaining > LastIntegrity + 1)
		{
			ActionSequence = null;
		}
		LastIntegrity = GatheringWindowReader.IntegrityRemaining;
		if (target != default(GatherTarget) && ShouldUseGivingLandOutOfOrder(target.Gatherable))
		{
			EnqueueActionWithDelay(delegate
			{
				UseAction(Actions.GivingLand);
			});
			return;
		}
		if (!LuckUsed && GatheringWindowReader.HasUnhidden)
		{
			LuckUsed = true;
		}
		if (target != default(GatherTarget) && !HasGivingLandBuff && ShouldUseLuck(target.Gatherable))
		{
			LuckUsed = true;
			EnqueueActionWithDelay(delegate
			{
				UseAction(Actions.Luck);
			});
			return;
		}
		var (flag, itemSlot) = GetItemSlotToGather(target);
		if (flag)
		{
			ConfigPreset configPreset = MatchConfigPreset(itemSlot.Item);
			ConfigPreset.GatheringActionsRec gatherableActions = configPreset.GatherableActions;
			if (configPreset.ChooseBestActionsAutomatically)
			{
				if (ShouldUseWise(GatheringWindowReader.IntegrityRemaining, GatheringWindowReader.IntegrityMax))
				{
					ActionSequence = null;
					EnqueueActionWithDelay(delegate
					{
						UseAction(Actions.Wise);
					});
					return;
				}
				if (ActionSequence == null)
				{
					Task<IEnumerable<Actions.BaseAction?>> task = RotationSolver.SolveAsync(itemSlot, configPreset, GatheringWindowReader);
					if (!task.Wait(1))
					{
						TaskManager.Enqueue(delegate
						{
							if (task.IsCompleted)
							{
								ActionSequence = task.Result.GetEnumerator();
							}
							return task.IsCompleted;
						});
						AutoStatus = "Calculating best action sequence...";
						return;
					}
					ActionSequence = task.Result.AsEnumerable().GetEnumerator();
				}
				if (!ActionSequence.MoveNext())
				{
					ActionSequence = null;
					EnqueueGatherItem(itemSlot);
					return;
				}
				Actions.BaseAction action = ActionSequence.Current;
				if (action != null)
				{
					EnqueueActionWithDelay(delegate
					{
						UseAction(action);
					});
				}
				else
				{
					EnqueueGatherItem(itemSlot);
				}
			}
			else if (ShouldUseWise(GatheringWindowReader.IntegrityRemaining, GatheringWindowReader.IntegrityMax))
			{
				EnqueueActionWithDelay(delegate
				{
					UseAction(Actions.Wise);
				});
			}
			else if (ShouldUseTwelvesBounty(itemSlot, gatherableActions))
			{
				EnqueueActionWithDelay(delegate
				{
					UseAction(Actions.TwelvesBounty);
				});
			}
			else if (ShouldUseGift2(itemSlot, gatherableActions))
			{
				EnqueueActionWithDelay(delegate
				{
					UseAction(Actions.Gift2);
				});
			}
			else if (ShouldUseGift1(itemSlot, gatherableActions))
			{
				EnqueueActionWithDelay(delegate
				{
					UseAction(Actions.Gift1);
				});
			}
			else if (ShouldUseTiding(itemSlot, gatherableActions))
			{
				EnqueueActionWithDelay(delegate
				{
					UseAction(Actions.Tidings);
				});
			}
			else if (ShouldUseSolidAgeGatherables(itemSlot, gatherableActions))
			{
				EnqueueActionWithDelay(delegate
				{
					UseAction(Actions.SolidAge);
				});
			}
			else if (ShouldUseGivingLand(itemSlot, configPreset))
			{
				EnqueueActionWithDelay(delegate
				{
					UseAction(Actions.GivingLand);
				});
			}
			else if (ShouldUseKingII(itemSlot, gatherableActions))
			{
				EnqueueActionWithDelay(delegate
				{
					UseAction(Actions.Yield2);
				});
			}
			else if (ShouldUseKingI(itemSlot, gatherableActions))
			{
				EnqueueActionWithDelay(delegate
				{
					UseAction(Actions.Yield1);
				});
			}
			else if (ShouldUseBountiful(itemSlot, gatherableActions))
			{
				EnqueueActionWithDelay(delegate
				{
					UseAction(Actions.Bountiful);
				});
			}
			else
			{
				EnqueueGatherItem(itemSlot);
			}
		}
		else
		{
			EnqueueGatherItem(itemSlot);
		}
	}

	private bool ShouldUseGivingLandOutOfOrder(Gatherable? desiredItem)
	{
		if (GatherBuddy.Config.AutoGatherConfig.UseGivingLandOnCooldown && desiredItem != null && desiredItem.NodeType == NodeType.Regular)
		{
			ItemSlot anyCrystalInNode = GetAnyCrystalInNode();
			if (anyCrystalInNode != null)
			{
				return ShouldUseGivingLand(anyCrystalInNode, MatchConfigPreset(anyCrystalInNode.Item));
			}
			return false;
		}
		return false;
	}

	private unsafe void UseAction(Actions.FishingAction act)
	{
		ActionManager* ptr = ActionManager.Instance();
		if (((ActionManager)ptr).GetActionStatus((ActionType)1, act.ActionId, 3758096384uL, true, true, (uint*)null) == 0)
		{
			((ActionManager)ptr).UseAction((ActionType)1, act.ActionId, 3758096384uL, 0u, (UseActionMode)0, 0u, (bool*)null);
		}
	}

	private unsafe void UseAction(Actions.BaseAction act)
	{
		ActionManager* ptr = ActionManager.Instance();
		if (((ActionManager)ptr).GetActionStatus((ActionType)1, act.ActionId, 3758096384uL, true, true, (uint*)null) == 0)
		{
			((ActionManager)ptr).UseAction((ActionType)1, act.ActionId, 3758096384uL, 0u, (UseActionMode)0, 0u, (bool*)null);
		}
	}

	private void EnqueueActionWithDelay(Action action, bool immediate = false)
	{
		uint executionDelay = GatherBuddy.Config.AutoGatherConfig.ExecutionDelay;
		if (immediate)
		{
			TaskManager.EnqueueImmediate(action);
		}
		else
		{
			TaskManager.Enqueue(action);
		}
		if (immediate)
		{
			TaskManager.EnqueueImmediate(() => CanAct);
			TaskManager.DelayNextImmediate((int)executionDelay);
		}
		else
		{
			TaskManager.Enqueue(() => CanAct);
			TaskManager.DelayNext((int)executionDelay);
		}
	}

	private void DoCollectibles()
	{
		GatheringMasterpieceReader? masterpieceReader = MasterpieceReader;
		if (masterpieceReader == null || !masterpieceReader.IsValid || CurrentCollectableRotation == null)
		{
			return;
		}
		int collectabilityCurrent = MasterpieceReader.CollectabilityCurrent;
		int integrityCurrent = MasterpieceReader.IntegrityCurrent;
		if (integrityCurrent > 0)
		{
			LastCollectability = collectabilityCurrent;
			LastIntegrity = integrityCurrent;
			Actions.BaseAction collectibleAction = CurrentCollectableRotation.GetNextAction(MasterpieceReader);
			EnqueueActionWithDelay(delegate
			{
				UseAction(collectibleAction);
			});
		}
	}

	private static bool ShouldUseWise(int integrity, int maxIntegrity)
	{
		if (integrity == maxIntegrity)
		{
			return false;
		}
		if (Player.Level < Actions.Wise.MinLevel)
		{
			return false;
		}
		if (!Player.Status.Any((IStatus s) => s.StatusId == Actions.SolidAge.EffectId))
		{
			return false;
		}
		return true;
	}

	private bool ShouldUseSolidAgeGatherables(ItemSlot slot, ConfigPreset.GatheringActionsRec config)
	{
		if (!CheckConditions(Actions.SolidAge, config.SolidAge, slot.Item, slot))
		{
			return false;
		}
		sbyte b = slot.Yield;
		if (((IEnumerable<IStatus>)((IBattleChara)Dalamud.Objects.LocalPlayer).StatusList).Any((IStatus s) => s.StatusId == Actions.Bountiful.EffectId))
		{
			b--;
		}
		if (((IEnumerable<IStatus>)((IBattleChara)Dalamud.Objects.LocalPlayer).StatusList).Any((IStatus s) => s.StatusId == Actions.BountifulII.EffectId))
		{
			b -= CalculateBountifulBonus(slot.Item);
		}
		if (b < config.SolidAge.MinYieldTotal)
		{
			return false;
		}
		return true;
	}

	private bool CheckConditions(Actions.BaseAction action, ConfigPreset.ActionConfig config, Gatherable item, ItemSlot slot, bool autoMode = false)
	{
		if (GatheringWindowReader == null || Player.Object == null)
		{
			return false;
		}
		if (!config.Enabled && !autoMode)
		{
			return false;
		}
		if (Player.Level < action.MinLevel)
		{
			return false;
		}
		if (((ICharacter)Player.Object).CurrentGp < action.GpCost)
		{
			return false;
		}
		if (((ICharacter)Player.Object).CurrentGp < config.MinGP && !autoMode)
		{
			return false;
		}
		if (((ICharacter)Player.Object).CurrentGp > config.MaxGP && !autoMode)
		{
			return false;
		}
		if (action.EffectId != 0 && Player.Status.Any((IStatus s) => s.StatusId == action.EffectId))
		{
			return false;
		}
		if (action.QuestId != 0 && !QuestManager.IsQuestComplete(action.QuestId))
		{
			return false;
		}
		if (action.EffectType == Actions.EffectType.CrystalsYield && !item.IsCrystal)
		{
			return false;
		}
		if (action.EffectType == Actions.EffectType.Integrity && GatheringWindowReader.IntegrityRemaining > Math.Min(2, GatheringWindowReader.IntegrityMax - 1))
		{
			return false;
		}
		Actions.EffectType effectType = action.EffectType;
		if (effectType != Actions.EffectType.Other && effectType != Actions.EffectType.GatherChance && slot.IsRare)
		{
			return false;
		}
		if (config is ConfigPreset.ActionConfigIntegrity actionConfigIntegrity && ((!autoMode && actionConfigIntegrity.MinIntegrity > GatheringWindowReader.IntegrityMax) || ((actionConfigIntegrity.FirstStepOnly || autoMode) && GatheringWindowReader.Touched)))
		{
			return false;
		}
		if (config is ConfigPreset.ActionConfigBoon actionConfigBoon && (slot.BoonChance == -1 || (!autoMode && (slot.BoonChance < actionConfigBoon.MinBoonChance || slot.BoonChance > actionConfigBoon.MaxBoonChance))))
		{
			return false;
		}
		if (action.EffectType == Actions.EffectType.BoonChance && slot.BoonChance == 100)
		{
			return false;
		}
		return true;
	}

	public static sbyte CalculateBountifulBonus(Gatherable item)
	{
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		if (!QuestManager.IsQuestComplete(Actions.BountifulII.QuestId))
		{
			return 1;
		}
		try
		{
			GatheringItem gatheringData = item.GatheringData;
			uint rowId = ((GatheringItem)(ref gatheringData)).GatheringItemLevel.RowId;
			ushort item2 = WorldData.IlvConvertTable[(int)rowId].BaseGathering;
			int gathering = DiscipleOfLand.Gathering;
			if (gathering >= item2 * 11 / 10)
			{
				return 3;
			}
			if (gathering >= item2 * 9 / 10)
			{
				return 2;
			}
			return 1;
		}
		catch (KeyNotFoundException)
		{
			return 1;
		}
	}

	private bool ActivateGatheringBuffs(bool activateTruth)
	{
		if (!Player.Status.Any((IStatus s) => s.StatusId == Actions.Prospect.EffectId) && Player.Level >= Actions.Prospect.MinLevel)
		{
			EnqueueActionWithDelay(delegate
			{
				UseAction(Actions.Prospect);
			});
			return true;
		}
		if (!Player.Status.Any((IStatus s) => s.StatusId == Actions.Sneak.EffectId) && Player.Level >= Actions.Sneak.MinLevel)
		{
			EnqueueActionWithDelay(delegate
			{
				UseAction(Actions.Sneak);
			});
			return true;
		}
		if (activateTruth && !Player.Status.Any((IStatus s) => s.StatusId == Actions.Truth.EffectId))
		{
			EnqueueActionWithDelay(delegate
			{
				UseAction(Actions.Truth);
			});
			return true;
		}
		return false;
	}

	private void QueueStartFishingTasks()
	{
		EnqueueActionWithDelay(delegate
		{
			UseAction(Actions.Cast);
		});
	}

	private void QueueQuitFishingTasks()
	{
		if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
		{
			AutoHook.SetAutoStartFishing?.Invoke(obj: false);
			AutoHook.SetPluginState?.Invoke(obj: false);
			EnqueueEnsureAutoHookDisabled();
		}
		EnqueueActionWithDelay(delegate
		{
			UseAction(Actions.Quit);
		});
		TaskManager.DelayNext(3000);
	}

	private void CleanupAutoHookIfNeeded(GatherTarget newTarget)
	{
		if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && _currentAutoHookTarget.HasValue && _currentAutoHookPresetName != null && _currentAutoHookTarget.Value.FishingSpot?.Id != newTarget.FishingSpot?.Id)
		{
			CleanupAutoHook();
		}
	}

	private void SetupAutoHookForFishing(GatherTarget target)
	{
		//IL_02d6: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0224: Unknown result type (might be due to invalid IL or missing references)
		//IL_024c: Unknown result type (might be due to invalid IL or missing references)
		if (!GatherBuddy.Config.AutoGatherConfig.UseAutoHook)
		{
			return;
		}
		if (!AutoHook.Enabled)
		{
			GatherBuddy.Log.Debug("[AutoGather] AutoHook not available, skipping preset generation");
		}
		else
		{
			if (target.Fish == null)
			{
				return;
			}
			CleanupAutoHookIfNeeded(target);
			bool isEnabled;
			Logger log;
			if (_currentAutoHookTarget?.Fish?.ItemId != target.Fish.ItemId || _currentAutoHookPresetName == null)
			{
				try
				{
					bool flag = target.Fish.Predators.Length != 0 && target.Fish.Predators.All(((global::GatherBuddy.Classes.Fish, int) p) => !p.Item1.IsSpearFish);
					global::GatherBuddy.Classes.Fish fish = target.Fish;
					if (!flag && target.Fish.Predators.Any())
					{
						var (fish2, num) = target.Fish.Predators.First();
						if ((SpearfishingSessionCatches.TryGetValue(fish2.ItemId, out var value) ? value : 0) < num)
						{
							fish = fish2;
							log = GatherBuddy.Log;
							Logger logger = log;
							Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(85, 2, log, out isEnabled);
							if (isEnabled)
							{
								builder.AppendLiteral("[AutoGather] Target fish ");
								builder.AppendFormatted(target.Fish.Name[GatherBuddy.Language]);
								builder.AppendLiteral(" first predator not met, using prerequisite fish ");
								builder.AppendFormatted(fish.Name[GatherBuddy.Language]);
								builder.AppendLiteral(" for preset");
							}
							logger.Debug(builder);
						}
						else
						{
							log = GatherBuddy.Log;
							Logger logger2 = log;
							Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(74, 1, log, out isEnabled);
							if (isEnabled)
							{
								builder2.AppendLiteral("[AutoGather] Target fish ");
								builder2.AppendFormatted(target.Fish.Name[GatherBuddy.Language]);
								builder2.AppendLiteral(" first predator met, using target fish for preset");
							}
							logger2.Debug(builder2);
						}
					}
					string text = fish.Name[GatherBuddy.Language];
					uint itemId = fish.ItemId;
					string text2 = null;
					bool flag2 = false;
					if (GatherBuddy.Config.AutoGatherConfig.UseExistingAutoHookPresets)
					{
						string text3 = null;
						if (flag)
						{
							uint itemId2 = target.Fish.ItemId;
							text3 = FindAutoHookPreset($"{itemId2}_Predators");
							if (text3 == null)
							{
								text3 = FindAutoHookPreset(itemId2.ToString());
							}
						}
						else
						{
							text3 = FindAutoHookPreset(itemId.ToString());
						}
						if (text3 != null)
						{
							text2 = text3;
							flag2 = true;
							log = GatherBuddy.Log;
							Logger logger3 = log;
							Logger.InformationInterpolatedStringHandler builder3 = new Logger.InformationInterpolatedStringHandler(38, 2, log, out isEnabled);
							if (isEnabled)
							{
								builder3.AppendLiteral("[AutoGather] Found user preset '");
								builder3.AppendFormatted(text2);
								builder3.AppendLiteral("' for ");
								builder3.AppendFormatted(text);
							}
							logger3.Information(builder3);
							AutoHook.SetPreset?.Invoke(text2);
						}
						else
						{
							log = GatherBuddy.Log;
							Logger logger4 = log;
							Logger.DebugInterpolatedStringHandler builder4 = new Logger.DebugInterpolatedStringHandler(65, 1, log, out isEnabled);
							if (isEnabled)
							{
								builder4.AppendLiteral("[AutoGather] No user preset found for fish ID ");
								builder4.AppendFormatted(itemId);
								builder4.AppendLiteral(", will generate one");
							}
							logger4.Debug(builder4);
						}
					}
					if (text2 == null)
					{
						global::GatherBuddy.Classes.Fish[] array = new global::GatherBuddy.Classes.Fish[1] { fish };
						if (fish == target.Fish && target.Fish.Predators.Count() > 1)
						{
							FishingSpot? fishingSpot = target.FishingSpot;
							if (fishingSpot != null && fishingSpot.IsShadowNode)
							{
								array = (from p in target.Fish.Predators.Skip(1)
									select p.Item1).ToList().Append<global::GatherBuddy.Classes.Fish>(target.Fish).ToArray();
								log = GatherBuddy.Log;
								Logger logger5 = log;
								Logger.DebugInterpolatedStringHandler builder5 = new Logger.DebugInterpolatedStringHandler(66, 2, log, out isEnabled);
								if (isEnabled)
								{
									builder5.AppendLiteral("[AutoGather] Building preset with ");
									builder5.AppendFormatted(array.Length);
									builder5.AppendLiteral(" fish for multi-predator chain: ");
									builder5.AppendFormatted(string.Join(", ", array.Select((global::GatherBuddy.Classes.Fish f) => f.Name[GatherBuddy.Language])));
								}
								logger5.Debug(builder5);
							}
						}
						text2 = $"GBR_{text.Replace(" ", "")}_{DateTime.Now:HHmmss}";
						if (flag)
						{
							log = GatherBuddy.Log;
							Logger logger6 = log;
							Logger.InformationInterpolatedStringHandler builder6 = new Logger.InformationInterpolatedStringHandler(44, 1, log, out isEnabled);
							if (isEnabled)
							{
								builder6.AppendLiteral("[AutoGather] Creating intuition presets for ");
								builder6.AppendFormatted(text);
							}
							logger6.Information(builder6);
							text2 += "_Predators";
						}
						else
						{
							log = GatherBuddy.Log;
							Logger logger7 = log;
							Logger.InformationInterpolatedStringHandler builder7 = new Logger.InformationInterpolatedStringHandler(45, 2, log, out isEnabled);
							if (isEnabled)
							{
								builder7.AppendLiteral("[AutoGather] Creating AutoHook preset '");
								builder7.AppendFormatted(text2);
								builder7.AppendLiteral("' for ");
								builder7.AppendFormatted(text);
							}
							logger7.Information(builder7);
						}
						bool flag3;
						if (fish.IsSpearFish)
						{
							flag3 = AutoHookService.ExportSpearfishingPresetToAutoHook(text2.Replace("_Predators", ""), array);
						}
						else
						{
							ConfigPreset gbrPreset = MatchConfigPreset(fish);
							flag3 = AutoHookService.ExportPresetToAutoHook(text2.Replace("_Predators", ""), array, gbrPreset, selectPreset: true);
						}
						if (!flag3)
						{
							GatherBuddy.Log.Error("[AutoGather] Failed to create AutoHook preset");
							return;
						}
					}
					_currentAutoHookTarget = target;
					_currentAutoHookPresetName = text2;
					_isCurrentPresetUserOwned = flag2;
					if (flag && !flag2)
					{
						string text4 = text2.Replace("_Predators", "");
						_currentAutoHookTargetPresetName = text4 + "_Target";
					}
					else
					{
						_currentAutoHookTargetPresetName = null;
					}
					if (target.Fish.IsSpearFish)
					{
						if (AutoHook.SetAutoGigState == null)
						{
							GatherBuddy.Log.Error("[AutoGather] SetAutoGigState IPC is null!");
						}
						else
						{
							AutoHook.SetAutoGigState(obj: true);
							_autoHookSetupComplete = true;
							GatherBuddy.Log.Information("[AutoGather] Called SetAutoGigState(true) via IPC");
						}
					}
					else if (AutoHook.SetPluginState == null)
					{
						GatherBuddy.Log.Error("[AutoGather] SetPluginState IPC is null!");
					}
					else
					{
						AutoHook.SetPluginState(obj: true);
						AutoHook.SetAutoStartFishing?.Invoke(obj: true);
						_autoHookSetupComplete = true;
						GatherBuddy.Log.Information("[AutoGather] AutoHook enabled for fishing");
					}
					string t = (flag2 ? "user" : "generated");
					log = GatherBuddy.Log;
					Logger logger8 = log;
					Logger.InformationInterpolatedStringHandler builder8 = new Logger.InformationInterpolatedStringHandler(75, 3, log, out isEnabled);
					if (isEnabled)
					{
						builder8.AppendLiteral("[AutoGather] AutoHook preset '");
						builder8.AppendFormatted(text2);
						builder8.AppendLiteral("' (");
						builder8.AppendFormatted(t);
						builder8.AppendLiteral(") for ");
						builder8.AppendFormatted(text);
						builder8.AppendLiteral(" selected and activated successfully");
					}
					logger8.Information(builder8);
					return;
				}
				catch (Exception ex)
				{
					log = GatherBuddy.Log;
					Logger logger9 = log;
					Logger.ErrorInterpolatedStringHandler builder9 = new Logger.ErrorInterpolatedStringHandler(44, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder9.AppendLiteral("[AutoGather] Exception setting up AutoHook: ");
						builder9.AppendFormatted(ex.Message);
					}
					logger9.Error(builder9);
					return;
				}
			}
			if (target.Fish.IsSpearFish)
			{
				AutoHook.SetAutoGigState?.Invoke(obj: true);
			}
			else
			{
				AutoHook.SetPluginState?.Invoke(obj: true);
				AutoHook.SetAutoStartFishing?.Invoke(obj: true);
			}
			log = GatherBuddy.Log;
			Logger logger10 = log;
			Logger.VerboseInterpolatedStringHandler builder10 = new Logger.VerboseInterpolatedStringHandler(51, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder10.AppendLiteral("[AutoGather] Re-enabled existing AutoHook preset '");
				builder10.AppendFormatted(_currentAutoHookPresetName);
				builder10.AppendLiteral("'");
			}
			logger10.Verbose(builder10);
		}
	}

	private void CleanupAutoHook()
	{
		if (!AutoHook.Enabled)
		{
			return;
		}
		bool isEnabled;
		try
		{
			if (_currentAutoHookPresetName != null)
			{
				if (_isCurrentPresetUserOwned)
				{
					Logger log = GatherBuddy.Log;
					Logger logger = log;
					Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(44, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder.AppendLiteral("[AutoGather] Preserving user-owned preset '");
						builder.AppendFormatted(_currentAutoHookPresetName);
						builder.AppendLiteral("'");
					}
					logger.Debug(builder);
				}
				else
				{
					AutoHook.SetPreset?.Invoke(_currentAutoHookPresetName);
					AutoHook.DeleteSelectedPreset?.Invoke();
					Logger log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(44, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("[AutoGather] Deleted GBR-generated preset '");
						builder2.AppendFormatted(_currentAutoHookPresetName);
						builder2.AppendLiteral("'");
					}
					logger2.Debug(builder2);
					if (_currentAutoHookTargetPresetName != null)
					{
						AutoHook.SetPreset?.Invoke(_currentAutoHookTargetPresetName);
						AutoHook.DeleteSelectedPreset?.Invoke();
						log = GatherBuddy.Log;
						Logger logger3 = log;
						Logger.DebugInterpolatedStringHandler builder3 = new Logger.DebugInterpolatedStringHandler(44, 1, log, out isEnabled);
						if (isEnabled)
						{
							builder3.AppendLiteral("[AutoGather] Deleted GBR-generated preset '");
							builder3.AppendFormatted(_currentAutoHookTargetPresetName);
							builder3.AppendLiteral("'");
						}
						logger3.Debug(builder3);
					}
				}
			}
			AutoHook.SetPluginState?.Invoke(obj: false);
			AutoHook.SetAutoStartFishing?.Invoke(obj: false);
			AutoHook.SetAutoGigState?.Invoke(obj: false);
			GatherBuddy.Log.Debug("[AutoGather] AutoHook/AutoGig disabled");
			if (_currentAutoHookTarget.HasValue)
			{
				global::GatherBuddy.Classes.Fish? fish = _currentAutoHookTarget.Value.Fish;
				if (fish != null && fish.IsSpearFish)
				{
					GatherBuddy.Log.Debug("[AutoGather] Calling UpdateSpearfishingCatches from CleanupAutoHook");
					UpdateSpearfishingCatches();
				}
			}
			_currentAutoHookTarget = null;
			_currentAutoHookPresetName = null;
			_currentAutoHookTargetPresetName = null;
			_isCurrentPresetUserOwned = false;
			_autoHookSetupComplete = false;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger4 = log;
			Logger.ErrorInterpolatedStringHandler builder4 = new Logger.ErrorInterpolatedStringHandler(45, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder4.AppendLiteral("[AutoGather] Exception cleaning up AutoHook: ");
				builder4.AppendFormatted(ex.Message);
			}
			logger4.Error(builder4);
		}
	}

	private string? FindAutoHookPreset(string fishId)
	{
		bool isEnabled;
		try
		{
			string text = Dalamud.PluginInterface.ConfigDirectory.Parent?.FullName;
			if (string.IsNullOrEmpty(text))
			{
				return null;
			}
			string text2 = Path.Combine(text, "AutoHook.json");
			if (!File.Exists(text2))
			{
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(42, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[AutoGather] AutoHook config not found at ");
					builder.AppendFormatted(text2);
				}
				logger.Debug(builder);
				return null;
			}
			JToken obj = JObject.Parse(File.ReadAllText(text2))["HookPresets"];
			JToken obj2 = ((obj != null) ? obj[(object)"CustomPresets"] : null);
			JArray val = (JArray)(object)((obj2 is JArray) ? obj2 : null);
			if (val == null)
			{
				GatherBuddy.Log.Debug("[AutoGather] No CustomPresets found in AutoHook config");
				return null;
			}
			foreach (JToken item in val)
			{
				string text3 = ((item == null) ? null : ((object)item[(object)"PresetName"])?.ToString());
				if (text3 != null && text3.Equals(fishId, StringComparison.Ordinal))
				{
					Logger log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(46, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("[AutoGather] Found matching preset in config: ");
						builder2.AppendFormatted(text3);
					}
					logger2.Debug(builder2);
					return text3;
				}
			}
			return null;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger3 = log;
			Logger.ErrorInterpolatedStringHandler builder3 = new Logger.ErrorInterpolatedStringHandler(44, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder3.AppendLiteral("[AutoGather] Error reading AutoHook config: ");
				builder3.AppendFormatted(ex.Message);
			}
			logger3.Error(builder3);
			return null;
		}
	}

	private unsafe bool HasCollectables()
	{
		//IL_00e5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ea: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_0138: Unknown result type (might be due to invalid IL or missing references)
		//IL_013e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0140: Invalid comparison between Unknown and I4
		if (!GatherBuddy.Config.CollectableConfig.AutoTurnInCollectables)
		{
			return false;
		}
		if (GatherBuddy.CollectableManager == null)
		{
			return false;
		}
		int collectableInventoryThreshold = GatherBuddy.Config.CollectableConfig.CollectableInventoryThreshold;
		if (collectableInventoryThreshold <= 0)
		{
			return false;
		}
		SubrowExcelSheet<CollectablesShopItem> subrowExcelSheet = Dalamud.GameData.GetSubrowExcelSheet<CollectablesShopItem>((ClientLanguage?)null, (string)null);
		HashSet<uint> hashSet = ((subrowExcelSheet == null) ? new HashSet<uint>() : (from r in ((IEnumerable<SubrowCollection<CollectablesShopItem>>)subrowExcelSheet).SelectMany((SubrowCollection<CollectablesShopItem> s) => (IEnumerable<CollectablesShopItem>)(object)s)
			select ((CollectablesShopItem)(ref r)).Item.RowId).ToHashSet());
		if (hashSet.Count == 0)
		{
			return false;
		}
		InventoryManager* ptr = InventoryManager.Instance();
		if (ptr == null)
		{
			return false;
		}
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		bool useInventoryFullThreshold = GatherBuddy.Config.CollectableConfig.UseInventoryFullThreshold;
		foreach (InventoryType inventoryType in InventoryTypes)
		{
			InventoryContainer* inventoryContainer = ((InventoryManager)ptr).GetInventoryContainer(inventoryType);
			if (inventoryContainer == null || !((InventoryContainer)inventoryContainer).IsLoaded)
			{
				continue;
			}
			num2 += ((InventoryContainer)inventoryContainer).Size;
			for (int num4 = 0; num4 < ((InventoryContainer)inventoryContainer).Size; num4++)
			{
				InventoryItem* inventorySlot = ((InventoryContainer)inventoryContainer).GetInventorySlot(num4);
				if (inventorySlot == null || ((InventoryItem)inventorySlot).ItemId == 0)
				{
					continue;
				}
				num3++;
				if ((((InventoryItem)inventorySlot).Flags & 8) > 0 && hashSet.Contains(((InventoryItem)inventorySlot).ItemId))
				{
					num++;
					if (!useInventoryFullThreshold && num >= collectableInventoryThreshold)
					{
						return true;
					}
				}
			}
		}
		bool isEnabled;
		if (useInventoryFullThreshold)
		{
			int inventoryFullThreshold = GatherBuddy.Config.CollectableConfig.InventoryFullThreshold;
			if (num3 >= inventoryFullThreshold && num > 0)
			{
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(84, 3, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[HasCollectables] Inventory at threshold (");
					builder.AppendFormatted(num3);
					builder.AppendLiteral("/");
					builder.AppendFormatted(inventoryFullThreshold);
					builder.AppendLiteral(") with ");
					builder.AppendFormatted(num);
					builder.AppendLiteral(" collectables - triggering turn-in");
				}
				logger.Debug(builder);
				return true;
			}
		}
		if (num3 >= num2 && num > 0)
		{
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(86, 3, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[HasCollectables] Inventory completely full (");
				builder2.AppendFormatted(num3);
				builder2.AppendLiteral("/");
				builder2.AppendFormatted(num2);
				builder2.AppendLiteral(") with ");
				builder2.AppendFormatted(num);
				builder2.AppendLiteral(" collectables - emergency turn-in");
			}
			logger2.Debug(builder2);
			return true;
		}
		return false;
	}

	public unsafe static int GetInventoryItemCount(uint itemRowId)
	{
		return ((InventoryManager)InventoryManager.Instance()).GetInventoryItemCount((itemRowId < 1000000) ? itemRowId : (itemRowId - 1000000), itemRowId >= 1000000, true, true, (short)0);
	}

	private static uint[] GetItemFoodProps(Item item)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		//IL_007a: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0082: Unknown result type (might be due to invalid IL or missing references)
		//IL_0086: Unknown result type (might be due to invalid IL or missing references)
		//IL_008b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0095: Unknown result type (might be due to invalid IL or missing references)
		//IL_009a: Unknown result type (might be due to invalid IL or missing references)
		//IL_009e: Unknown result type (might be due to invalid IL or missing references)
		uint rowId = ((Item)(ref item)).ItemUICategory.RowId;
		if ((rowId == 44 || rowId == 46) && ((Item)(ref item)).ItemAction.IsValid)
		{
			ItemAction value = ((Item)(ref item)).ItemAction.Value;
			ushort num = ((ItemAction)(ref value)).Data[0];
			if (num == 48 || num == 49)
			{
				ExcelSheet<ItemFood> excelSheet = Dalamud.GameData.GetExcelSheet<ItemFood>((ClientLanguage?)null, (string)null);
				value = ((Item)(ref item)).ItemAction.Value;
				ItemFood row = excelSheet.GetRow((uint)((ItemAction)(ref value)).Data[1]);
				return (from v in (IEnumerable<ParamsStruct>)(object)((ItemFood)(ref row)).Params
					where ((ParamsStruct)(ref v)).BaseParam.IsValid
					select ((ParamsStruct)(ref v)).BaseParam.RowId).ToArray() ?? Array.Empty<uint>();
			}
		}
		return Array.Empty<uint>();
	}

	private static bool IsItemCordial(Item item)
	{
		uint rowId = ((Item)(ref item)).RowId;
		if (rowId == 6141 || rowId == 12669 || rowId == 16911)
		{
			return true;
		}
		return false;
	}

	private static bool IsItemDoLFood(Item item)
	{
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		bool flag;
		switch (((Item)(ref item)).RowId)
		{
		case 4650u:
		case 4728u:
		case 4745u:
		case 4751u:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return true;
		}
		if (((Item)(ref item)).ItemUICategory.RowId != 46)
		{
			return false;
		}
		return GetItemFoodProps(item).Any((uint p) => (p == 10 || p - 72 <= 1) ? true : false);
	}

	private static bool IsItemDoLPotion(Item item)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		if (((Item)(ref item)).ItemUICategory.RowId != 44)
		{
			return false;
		}
		return GetItemFoodProps(item).Any((uint p) => (p == 10 || p - 68 <= 1 || p - 72 <= 1) ? true : false);
	}

	private static bool IsItemDoLManual(Item item)
	{
		switch (((Item)(ref item)).RowId)
		{
		case 4633u:
		case 4635u:
		case 12668u:
		case 26553u:
			return true;
		default:
			return false;
		}
	}

	private static bool IsItemDoLSquadronManual(Item item)
	{
		return SquadronManualItemIdBuffId.ContainsKey(((Item)(ref item)).RowId);
	}

	private static bool IsItemDoLSquadronPass(Item item)
	{
		return SquadronPassItemIdBuffId.ContainsKey(((Item)(ref item)).RowId);
	}

	public bool GetIsFoodBuffUp(uint itemId)
	{
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_011a: Unknown result type (might be due to invalid IL or missing references)
		//IL_011f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0123: Unknown result type (might be due to invalid IL or missing references)
		//IL_0128: Unknown result type (might be due to invalid IL or missing references)
		//IL_0092: Unknown result type (might be due to invalid IL or missing references)
		//IL_0097: Unknown result type (might be due to invalid IL or missing references)
		//IL_009b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
		IStatus val = ((IEnumerable<IStatus>)Player.Status).FirstOrDefault((Func<IStatus, bool>)((IStatus s) => s.StatusId == 48));
		if (val == null)
		{
			return false;
		}
		Item val2 = ((IEnumerable<Item>)PossibleFoods).FirstOrDefault((Func<Item, bool>)((Item item) => new uint[2]
		{
			((Item)(ref item)).RowId,
			((Item)(ref item)).RowId + 1000000
		}.Contains(itemId)));
		ItemAction valueOrDefault;
		ItemAction? valueNullable;
		if (itemId > 1000000)
		{
			ushort param = val.Param;
			valueNullable = ((Item)(ref val2)).ItemAction.ValueNullable;
			ushort? obj;
			if (!valueNullable.HasValue)
			{
				obj = null;
			}
			else
			{
				valueOrDefault = valueNullable.GetValueOrDefault();
				obj = ((ItemAction)(ref valueOrDefault)).DataHQ[1];
			}
			return param == obj + 10000;
		}
		ushort param2 = val.Param;
		valueNullable = ((Item)(ref val2)).ItemAction.ValueNullable;
		ushort? obj2;
		if (!valueNullable.HasValue)
		{
			obj2 = null;
		}
		else
		{
			valueOrDefault = valueNullable.GetValueOrDefault();
			obj2 = ((ItemAction)(ref valueOrDefault)).Data[1];
		}
		return param2 == obj2;
	}

	public bool GetIsPotionBuffUp(uint itemId)
	{
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_011a: Unknown result type (might be due to invalid IL or missing references)
		//IL_011f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0123: Unknown result type (might be due to invalid IL or missing references)
		//IL_0128: Unknown result type (might be due to invalid IL or missing references)
		//IL_0092: Unknown result type (might be due to invalid IL or missing references)
		//IL_0097: Unknown result type (might be due to invalid IL or missing references)
		//IL_009b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
		IStatus val = ((IEnumerable<IStatus>)Player.Status).FirstOrDefault((Func<IStatus, bool>)((IStatus s) => s.StatusId == 49));
		if (val == null)
		{
			return false;
		}
		Item val2 = ((IEnumerable<Item>)PossiblePotions).FirstOrDefault((Func<Item, bool>)((Item item) => new uint[2]
		{
			((Item)(ref item)).RowId,
			((Item)(ref item)).RowId + 1000000
		}.Contains(itemId)));
		ItemAction valueOrDefault;
		ItemAction? valueNullable;
		if (itemId > 1000000)
		{
			ushort param = val.Param;
			valueNullable = ((Item)(ref val2)).ItemAction.ValueNullable;
			ushort? obj;
			if (!valueNullable.HasValue)
			{
				obj = null;
			}
			else
			{
				valueOrDefault = valueNullable.GetValueOrDefault();
				obj = ((ItemAction)(ref valueOrDefault)).DataHQ[1];
			}
			return param == obj + 10000;
		}
		ushort param2 = val.Param;
		valueNullable = ((Item)(ref val2)).ItemAction.ValueNullable;
		ushort? obj2;
		if (!valueNullable.HasValue)
		{
			obj2 = null;
		}
		else
		{
			valueOrDefault = valueNullable.GetValueOrDefault();
			obj2 = ((ItemAction)(ref valueOrDefault)).Data[1];
		}
		return param2 == obj2;
	}

	public bool GetIsSquadronManualBuffUp(uint itemId)
	{
		if (SquadronManualItemIdBuffId.TryGetValue(itemId, out var requiredBuffId))
		{
			return Player.Status.Any((IStatus s) => s.StatusId == requiredBuffId);
		}
		return false;
	}

	public bool GetIsSquadronPassBuffUp(uint itemId)
	{
		if (SquadronPassItemIdBuffId.TryGetValue(itemId, out var requiredBuffId))
		{
			return Player.Status.Any((IStatus s) => s.StatusId == requiredBuffId);
		}
		return false;
	}

	private unsafe void UseItem(uint itemId)
	{
		((ActionManager)ActionManager.Instance()).UseAction((ActionType)2, itemId, 3758096384uL, 65535u, (UseActionMode)0, 0u, (bool*)null);
	}

	private bool DoUseConsumablesWithoutCastTime(ConfigPreset config, bool skipThrottle = false)
	{
		if (Throttler.Throttle("DoUseConsumablesWithoutCastTime", 5000) || skipThrottle)
		{
			if (config.Consumables.Cordial.Enabled && config.Consumables.Cordial.ItemId != 0 && !IsCordialOnCooldown && Player.Object != null && ((ICharacter)Player.Object).CurrentGp >= config.Consumables.Cordial.MinGP && ((ICharacter)Player.Object).CurrentGp <= config.Consumables.Cordial.MaxGP && ((ICharacter)Player.Object).CurrentGp < ((ICharacter)Player.Object).MaxGp && GetInventoryItemCount(config.Consumables.Cordial.ItemId) > 0)
			{
				EnqueueActionWithDelay(delegate
				{
					UseItem(config.Consumables.Cordial.ItemId);
				});
				return true;
			}
			if (config.Consumables.Food.Enabled && config.Consumables.Food.ItemId != 0 && !GetIsFoodBuffUp(config.Consumables.Food.ItemId) && GetInventoryItemCount(config.Consumables.Food.ItemId) > 0)
			{
				EnqueueActionWithDelay(delegate
				{
					UseItem(config.Consumables.Food.ItemId);
				});
				return true;
			}
			if (config.Consumables.Potion.Enabled && config.Consumables.Potion.ItemId != 0 && !GetIsPotionBuffUp(config.Consumables.Potion.ItemId) && GetInventoryItemCount(config.Consumables.Potion.ItemId) > 0)
			{
				EnqueueActionWithDelay(delegate
				{
					UseItem(config.Consumables.Potion.ItemId);
				});
				return true;
			}
		}
		return false;
	}

	private uint GetConsumablesWithCastTime(ConfigPreset config)
	{
		if (config.Consumables.Manual.Enabled && config.Consumables.Manual.ItemId != 0 && !IsManualBuffUp && GetInventoryItemCount(config.Consumables.Manual.ItemId) > 0)
		{
			return config.Consumables.Manual.ItemId;
		}
		if (config.Consumables.SquadronManual.Enabled && config.Consumables.SquadronManual.ItemId != 0 && !GetIsSquadronManualBuffUp(config.Consumables.SquadronManual.ItemId) && GetInventoryItemCount(config.Consumables.SquadronManual.ItemId) > 0)
		{
			return config.Consumables.SquadronManual.ItemId;
		}
		if (config.Consumables.SquadronPass.Enabled && config.Consumables.SquadronPass.ItemId != 0 && !GetIsSquadronPassBuffUp(config.Consumables.SquadronPass.ItemId) && GetInventoryItemCount(config.Consumables.SquadronPass.ItemId) > 0)
		{
			return config.Consumables.SquadronPass.ItemId;
		}
		return 0u;
	}

	public AutoGather(GatherBuddy plugin)
	{
		//IL_014a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0154: Expected O, but got Unknown
		//IL_0160: Unknown result type (might be due to invalid IL or missing references)
		//IL_016a: Expected O, but got Unknown
		TaskManager = new TaskManager(Dalamud.Framework);
		TaskManager.ShowDebug = false;
		_plugin = plugin;
		_soundHelper = new SoundHelper();
		_advancedUnstuck = new AdvancedUnstuck();
		_activeItemList = new ActiveItemList(plugin.AutoGatherListsManager, this);
		_diadem = new Diadem();
		ArtisanExporter = new Reflection.ArtisanExporter(plugin.AutoGatherListsManager);
		Dalamud.Chat.CheckMessageHandled += new OnCheckMessageHandledDelegate(OnMessageHandled);
		Dalamud.ToastGui.QuestToast += new OnQuestToastDelegate(OnQuestToast);
		_plugin.FishRecorder.Parser.CaughtFish += OnFishCaught;
	}

	private void OnFishCaught(global::GatherBuddy.Classes.Fish arg1, ushort arg2, byte arg3, bool arg4, bool arg5)
	{
		PreviouslyCaughtFish = LastCaughtFish;
		LastCaughtFish = arg1;
		bool isEnabled;
		Logger log;
		if (_consecutiveAmissCount > 0)
		{
			log = GatherBuddy.Log;
			Logger logger = log;
			Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(70, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[AutoGather] Fish caught successfully! Amiss counter reset from ");
				builder.AppendFormatted(_consecutiveAmissCount);
				builder.AppendLiteral(" to 0.");
			}
			logger.Information(builder);
			_consecutiveAmissCount = 0;
		}
		if (!GatherBuddy.Config.AutoGatherConfig.UseAutoHook || !AutoHook.Enabled || _currentAutoHookTarget?.Fish?.ItemId != arg1.ItemId)
		{
			return;
		}
		uint quantity = _currentAutoHookTarget.Value.Quantity;
		int inventoryCount = arg1.GetInventoryCount();
		if (inventoryCount < quantity)
		{
			return;
		}
		log = GatherBuddy.Log;
		Logger logger2 = log;
		Logger.InformationInterpolatedStringHandler builder2 = new Logger.InformationInterpolatedStringHandler(72, 2, log, out isEnabled);
		if (isEnabled)
		{
			builder2.AppendLiteral("[AutoGather] Target fish count reached (");
			builder2.AppendFormatted(inventoryCount);
			builder2.AppendLiteral("/");
			builder2.AppendFormatted(quantity);
			builder2.AppendLiteral("), stopping fishing immediately");
		}
		logger2.Information(builder2);
		AutoHook.SetPluginState?.Invoke(obj: false);
		AutoHook.SetAutoStartFishing?.Invoke(obj: false);
		TaskManager.Enqueue(delegate
		{
			if (IsFishing)
			{
				CleanupAutoHook();
				QueueQuitFishingTasks();
				_activeItemList.ForceRefresh();
			}
			return true;
		});
	}

	private void OnQuestToast(ref SeString message, ref QuestToastOptions options, ref bool isHandled)
	{
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		//IL_007a: Unknown result type (might be due to invalid IL or missing references)
		bool isEnabled;
		try
		{
			string text = message.TextValue;
			if (string.IsNullOrEmpty(text) || text.Length < 10)
			{
				return;
			}
			if (_cachedLogMessages == null)
			{
				_cachedLogMessages = Dalamud.GameData.GetExcelSheet<LogMessage>((ClientLanguage?)null, (string)null);
			}
			if (_cachedLogMessages == null)
			{
				return;
			}
			LogMessage val = ((IEnumerable<LogMessage>)_cachedLogMessages).FirstOrDefault((Func<LogMessage, bool>)delegate(LogMessage x)
			{
				//IL_0002: Unknown result type (might be due to invalid IL or missing references)
				//IL_0007: Unknown result type (might be due to invalid IL or missing references)
				ReadOnlySeString text2 = ((LogMessage)(ref x)).Text;
				return ((ReadOnlySeString)(ref text2)).ExtractText() == text;
			});
			if (((LogMessage)(ref val)).RowId == 0)
			{
				return;
			}
			if (((LogMessage)(ref val)).RowId == 5517)
			{
				if (_processingFishingToast)
				{
					GatherBuddy.Log.Debug("[AutoGather] Ignoring duplicate wary toast while processing previous one.");
					return;
				}
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.WarningInterpolatedStringHandler builder = new Logger.WarningInterpolatedStringHandler(62, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[AutoGather] Fish wary warning (ID: ");
					builder.AppendFormatted(((LogMessage)(ref val)).RowId);
					builder.AppendLiteral("): '");
					builder.AppendFormatted(text);
					builder.AppendLiteral("' - simple relocation.");
				}
				logger.Warning(builder);
				_fishWaryDetected = true;
			}
			else
			{
				if (((LogMessage)(ref val)).RowId != 3516)
				{
					return;
				}
				if (_processingFishingToast)
				{
					GatherBuddy.Log.Debug("[AutoGather] Ignoring duplicate amiss toast while processing previous one.");
					return;
				}
				_consecutiveAmissCount++;
				Logger log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.WarningInterpolatedStringHandler builder2 = new Logger.WarningInterpolatedStringHandler(52, 3, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("[AutoGather] Fish amiss detected (ID: ");
					builder2.AppendFormatted(((LogMessage)(ref val)).RowId);
					builder2.AppendLiteral(", count: ");
					builder2.AppendFormatted(_consecutiveAmissCount);
					builder2.AppendLiteral("): '");
					builder2.AppendFormatted(text);
					builder2.AppendLiteral("'");
				}
				logger2.Warning(builder2);
				_fishDetectedPlayer = true;
			}
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			Logger logger3 = log;
			Logger.ErrorInterpolatedStringHandler builder3 = new Logger.ErrorInterpolatedStringHandler(43, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder3.AppendLiteral("[AutoGather] Failed to handle quest toast: ");
				builder3.AppendFormatted(t);
			}
			logger3.Error(builder3);
		}
	}

	private void OnMessageHandled(XivChatType type, int timestamp, ref SeString sender, ref SeString message, ref bool isHandled)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Invalid comparison between Unknown and I4
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		bool isEnabled;
		try
		{
			if ((int)type != 2243)
			{
				return;
			}
			string text = message.TextValue;
			ExcelSheet<LogMessage> excelSheet = Dalamud.GameData.GetExcelSheet<LogMessage>((ClientLanguage?)null, (string)null);
			uint? obj;
			if (excelSheet == null)
			{
				obj = null;
			}
			else
			{
				LogMessage val = ((IEnumerable<LogMessage>)excelSheet).FirstOrDefault((Func<LogMessage, bool>)((LogMessage x) => ((object)((LogMessage)(ref x)).Text/*cast due to .constrained prefix*/).ToString() == text));
				obj = ((LogMessage)(ref val)).RowId;
			}
			uint? num = obj;
			LureSuccess = GatherBuddy.GameData.Fishes.Values.FirstOrDefault(delegate(global::GatherBuddy.Classes.Fish f)
			{
				//IL_001d: Unknown result type (might be due to invalid IL or missing references)
				//IL_0022: Unknown result type (might be due to invalid IL or missing references)
				//IL_0026: Unknown result type (might be due to invalid IL or missing references)
				//IL_0037: Unknown result type (might be due to invalid IL or missing references)
				//IL_003c: Unknown result type (might be due to invalid IL or missing references)
				//IL_004a: Unknown result type (might be due to invalid IL or missing references)
				//IL_004f: Unknown result type (might be due to invalid IL or missing references)
				FishParameter? fishData = f.FishData;
				ReadOnlySeString? obj2;
				if (!fishData.HasValue)
				{
					obj2 = null;
				}
				else
				{
					FishParameter valueOrDefault = fishData.GetValueOrDefault();
					obj2 = ((FishParameter)(ref valueOrDefault)).Unknown_70_1;
				}
				ReadOnlySeString? val2 = obj2;
				ReadOnlySeString val3 = ReadOnlySeString.op_Implicit(text);
				return val2.HasValue && val2.GetValueOrDefault() == val3;
			}) != null;
			if (!LureSuccess)
			{
				switch (num)
				{
				case 5565u:
				case 5569u:
					isEnabled = true;
					break;
				default:
					isEnabled = false;
					break;
				}
				LureSuccess = isEnabled;
			}
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(26, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Failed to handle message: ");
				builder.AppendFormatted(t);
			}
			log.Error(builder);
		}
	}

	public bool GoHome()
	{
		StopNavigation();
		if (WentHome)
		{
			return false;
		}
		WentHome = true;
		if (Dalamud.Conditions[(ConditionFlag)34])
		{
			return false;
		}
		if (Lifestream.Enabled && !Lifestream.IsBusy())
		{
			string text = GatherBuddy.Config.AutoGatherConfig.LifestreamCommand;
			if (text.Contains("/li "))
			{
				text = text.Replace("/li ", "");
			}
			Lifestream.ExecuteCommand(text);
			TaskManager.EnqueueImmediate(() => !Lifestream.IsBusy(), 120000, "Wait until Lifestream is done");
			return true;
		}
		GatherBuddy.Log.Warning("Lifestream not found or not ready");
		return false;
	}

	private unsafe void DisableQuickGathering()
	{
		try
		{
			RaptureAtkModule* ptr = RaptureAtkModule.Instance();
			if (ptr != null)
			{
				((RaptureAtkModule)ptr).QuickGatheringEnabled = false;
			}
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(35, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Failed to disable Quick Gathering: ");
				builder.AppendFormatted(ex.Message);
			}
			log.Error(builder);
		}
	}

	public unsafe void DoAutoGather()
	{
		//IL_0152: Unknown result type (might be due to invalid IL or missing references)
		//IL_0158: Invalid comparison between Unknown and I4
		//IL_05ca: Unknown result type (might be due to invalid IL or missing references)
		//IL_05d0: Invalid comparison between Unknown and I4
		//IL_0cec: Unknown result type (might be due to invalid IL or missing references)
		//IL_0cf1: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ec0: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ec5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ed5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0eda: Unknown result type (might be due to invalid IL or missing references)
		//IL_0f1b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0f20: Unknown result type (might be due to invalid IL or missing references)
		//IL_0f24: Unknown result type (might be due to invalid IL or missing references)
		//IL_0f29: Unknown result type (might be due to invalid IL or missing references)
		//IL_0f2d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0f32: Unknown result type (might be due to invalid IL or missing references)
		//IL_0eea: Unknown result type (might be due to invalid IL or missing references)
		//IL_0eef: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ef3: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ef8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0efc: Unknown result type (might be due to invalid IL or missing references)
		//IL_0f01: Unknown result type (might be due to invalid IL or missing references)
		//IL_1454: Unknown result type (might be due to invalid IL or missing references)
		//IL_1459: Unknown result type (might be due to invalid IL or missing references)
		//IL_1466: Unknown result type (might be due to invalid IL or missing references)
		//IL_146b: Unknown result type (might be due to invalid IL or missing references)
		//IL_1478: Unknown result type (might be due to invalid IL or missing references)
		//IL_147d: Unknown result type (might be due to invalid IL or missing references)
		//IL_148a: Unknown result type (might be due to invalid IL or missing references)
		//IL_148f: Unknown result type (might be due to invalid IL or missing references)
		//IL_14ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_14cf: Unknown result type (might be due to invalid IL or missing references)
		//IL_14e4: Unknown result type (might be due to invalid IL or missing references)
		//IL_14f9: Unknown result type (might be due to invalid IL or missing references)
		//IL_16f4: Unknown result type (might be due to invalid IL or missing references)
		//IL_15b4: Unknown result type (might be due to invalid IL or missing references)
		//IL_1734: Unknown result type (might be due to invalid IL or missing references)
		//IL_1709: Unknown result type (might be due to invalid IL or missing references)
		//IL_1625: Unknown result type (might be due to invalid IL or missing references)
		//IL_162c: Unknown result type (might be due to invalid IL or missing references)
		//IL_15c0: Unknown result type (might be due to invalid IL or missing references)
		//IL_131d: Unknown result type (might be due to invalid IL or missing references)
		//IL_1322: Unknown result type (might be due to invalid IL or missing references)
		//IL_1326: Unknown result type (might be due to invalid IL or missing references)
		//IL_132b: Unknown result type (might be due to invalid IL or missing references)
		//IL_132f: Unknown result type (might be due to invalid IL or missing references)
		//IL_1334: Unknown result type (might be due to invalid IL or missing references)
		//IL_1338: Unknown result type (might be due to invalid IL or missing references)
		//IL_133d: Unknown result type (might be due to invalid IL or missing references)
		//IL_1778: Unknown result type (might be due to invalid IL or missing references)
		//IL_1740: Unknown result type (might be due to invalid IL or missing references)
		//IL_163b: Unknown result type (might be due to invalid IL or missing references)
		//IL_1642: Unknown result type (might be due to invalid IL or missing references)
		//IL_1784: Unknown result type (might be due to invalid IL or missing references)
		//IL_1651: Unknown result type (might be due to invalid IL or missing references)
		//IL_1658: Unknown result type (might be due to invalid IL or missing references)
		ushort territoryType = Dalamud.ClientState.TerritoryType;
		if (_lastTerritory != territoryType)
		{
			_lastTerritory = territoryType;
			_diademPathIndex = -1;
			bool flag = territoryType == Diadem.Territory.Id;
			bool flag2 = _lastTerritory == Diadem.Territory.Id;
			if (flag && !flag2)
			{
				_autoRetainerWasEnabledBeforeDiadem = GatherBuddy.Config.AutoGatherConfig.AutoRetainerMultiMode;
				if (_autoRetainerWasEnabledBeforeDiadem)
				{
					GatherBuddy.Config.AutoGatherConfig.AutoRetainerMultiMode = false;
					GatherBuddy.Log.Information("Temporarily disabled AutoRetainer integration while in Diadem/Firmament");
				}
			}
			else if (!flag && flag2 && _autoRetainerWasEnabledBeforeDiadem)
			{
				GatherBuddy.Config.AutoGatherConfig.AutoRetainerMultiMode = true;
				GatherBuddy.Log.Information("Re-enabled AutoRetainer integration after leaving Diadem/Firmament");
				_autoRetainerWasEnabledBeforeDiadem = false;
			}
		}
		if (LuckUsed)
		{
			if (IsGathering)
			{
				GatheringReader? gatheringWindowReader = GatheringWindowReader;
				if (gatheringWindowReader != null && gatheringWindowReader.IntegrityRemaining != 0)
				{
					goto IL_00fe;
				}
			}
			LuckUsed = false;
		}
		goto IL_00fe;
		IL_00fe:
		if (!Enabled)
		{
			return;
		}
		if (!IsGathering && _currentGatherTarget.HasValue)
		{
			GatherTarget value = _currentGatherTarget.Value;
			IGameObject val = Dalamud.Targets.Target ?? Dalamud.Targets.PreviousTarget;
			if (val != null && (int)val.ObjectKind == 6)
			{
				_activeItemList.MarkVisited(val);
				Gatherable gatherable = value.Gatherable;
				GatheringNode node = value.Node;
				FishingSpot fishingSpot = value.FishingSpot;
				if (gatherable != null && (gatherable.NodeType == NodeType.Regular || gatherable.NodeType == NodeType.Ephemeral) && VisitedNodes.LastOrDefault() != val.BaseId && node != null && node.WorldPositions.ContainsKey(val.BaseId))
				{
					FarNodesSeenSoFar.Clear();
					while (VisitedNodes.Count > ((node.WorldPositions.Count <= 4) ? 2 : 4) - 1)
					{
						VisitedNodes.RemoveAt(0);
					}
					if (node.WorldPositions.Count > 2)
					{
						VisitedNodes.Add(val.BaseId);
					}
				}
				else
				{
					global::GatherBuddy.Classes.Fish? fish = value.Fish;
					if (fish != null && fish.IsSpearFish && fishingSpot != null && VisitedNodes.LastOrDefault() != val.BaseId && fishingSpot.WorldPositions.ContainsKey(val.BaseId))
					{
						FarNodesSeenSoFar.Clear();
						while (VisitedNodes.Count > ((fishingSpot.WorldPositions.Count <= 4) ? 2 : 4) - 1)
						{
							VisitedNodes.RemoveAt(0);
						}
						if (fishingSpot.WorldPositions.Count > 2)
						{
							VisitedNodes.Add(val.BaseId);
						}
					}
				}
			}
			_currentGatherTarget = null;
		}
		if (HandleFishingCollectable())
		{
			return;
		}
		HandlePathfinding();
		if (Dalamud.Conditions[(ConditionFlag)61] && IsPathing)
		{
			StopNavigation();
		}
		if (TaskManager.IsBusy)
		{
			return;
		}
		if (!_homeWorldWarning && !Functions.OnHomeWorld())
		{
			_homeWorldWarning = true;
			Communicator.PrintError("You are not on your home world, some items will not be gatherable.");
		}
		if (DiscipleOfLand.NextTreasureMapAllowance == DateTime.MinValue)
		{
			AutoStatus = "Refreshing timers...";
			DiscipleOfLand.RefreshNextTreasureMapAllowance();
			return;
		}
		if (!CanAct && !_diademQueuingInProgress)
		{
			if (!Dalamud.Conditions[(ConditionFlag)42])
			{
				AutoStatus = "Player is busy...";
			}
			return;
		}
		if (FreeInventorySlots == 0)
		{
			CollectableManager collectableManager = GatherBuddy.CollectableManager;
			if (collectableManager != null && collectableManager.IsRunning)
			{
				AutoStatus = "Turning in collectables...";
			}
			else if (HasReducibleItems())
			{
				if (Player.Job != 18 || !GatherBuddy.Config.AutoGatherConfig.DeferReductionDuringFishingBuffs || (!IsFishing && !HasActiveFishingBuff()))
				{
					if (IsGathering)
					{
						CloseGatheringAddons();
					}
					else
					{
						ReduceItems(reduceAll: false);
					}
				}
			}
			else if (HasCollectables())
			{
				GatherBuddy.Log.Information("[AutoGather] Inventory full with collectables - starting turn-in");
				AutoStatus = "Turning in collectables...";
				if (IsGathering)
				{
					CloseGatheringAddons();
				}
				else
				{
					GatherBuddy.CollectableManager?.Start();
				}
			}
			else
			{
				AbortAutoGather("Inventory is full");
			}
			return;
		}
		bool isEnabled;
		if (Player.Job == 18 && _currentGatherTarget.HasValue && IsFishing)
		{
			GatherTarget valueOrDefault = _currentGatherTarget.GetValueOrDefault();
			if (FishingSpotData.TryGetValue(valueOrDefault, out (Vector3, Angle, DateTime) value2) && GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes > 0 && value2.Item3 < DateTime.Now)
			{
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(78, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[AutoGather] Fishing spot timer expired in main loop (");
					builder.AppendFormatted(GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes);
					builder.AppendLiteral(" minutes), relocating...");
				}
				logger.Information(builder);
				if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
				{
					AutoHook.SetPluginState?.Invoke(obj: false);
					AutoHook.SetAutoStartFishing?.Invoke(obj: false);
				}
				QueueQuitFishingTasks();
				return;
			}
		}
		if (IsGathering)
		{
			if (!_currentGatherTarget.HasValue)
			{
				_currentGatherTarget = _activeItemList.CurrentOrDefault;
			}
			if (!GatherBuddy.Config.AutoGatherConfig.DoGathering)
			{
				return;
			}
			StopNavigation();
			if (Player.Job == 18)
			{
				AutoStatus = "Fishing...";
				GatherTarget valueOrDefault2 = _currentGatherTarget.GetValueOrDefault();
				IGameObject target = Dalamud.Targets.Target;
				bool flag3 = target != null && (int)target.ObjectKind == 6;
				if (flag3 && valueOrDefault2.Fish != null)
				{
					_wasGatheringSpearfish = true;
					ref GatherTarget? currentGatherTarget = ref _currentGatherTarget;
					_wasAtShadowNode = currentGatherTarget.HasValue && currentGatherTarget.GetValueOrDefault().FishingSpot?.IsShadowNode == true;
					uint itemId = valueOrDefault2.Fish.ItemId;
					uint valueOrDefault3 = (_currentAutoHookTarget?.Fish?.ItemId).GetValueOrDefault();
					DateTime now = DateTime.Now;
					if (!_currentAutoHookTarget.HasValue || valueOrDefault3 != itemId)
					{
						SetupAutoHookForFishing(valueOrDefault2);
						_lastAutoHookSetupTime = now;
						_autoHookSetupComplete = false;
					}
					else if (!_autoHookSetupComplete && (now - _lastAutoHookSetupTime).TotalSeconds >= 1.0)
					{
						SetupAutoHookForFishing(valueOrDefault2);
						_lastAutoHookSetupTime = now;
					}
					return;
				}
				GatherTarget nextOrDefault = _activeItemList.GetNextOrDefault();
				if (!flag3 && (nextOrDefault == default(GatherTarget) || nextOrDefault.Item != _currentGatherTarget?.Item))
				{
					if (IsFishing && AutoHook.Enabled)
					{
						AutoHook.SetAutoStartFishing(obj: false);
						return;
					}
					CleanupAutoHook();
					QueueQuitFishingTasks();
				}
				else
				{
					if (GatherBuddy.Config.AutoGatherConfig.UseNavigation)
					{
						DoFishMovement(valueOrDefault2);
					}
					DoFishingTasks(valueOrDefault2);
				}
				return;
			}
			AutoStatus = "Gathering...";
			try
			{
				DoActionTasks(_currentGatherTarget.Value);
				return;
			}
			catch (NoGatherableItemsInNodeException)
			{
				CloseGatheringAddons();
				return;
			}
			catch (NoCollectableActionsException)
			{
				Communicator.PrintError("Unable to pick a collectability increasing action to use. Make sure that at least one of the collectable actions is enabled.");
				AbortAutoGather();
				return;
			}
		}
		if (AutoRetainer.IsEnabled && GatherBuddy.Config.AutoGatherConfig.AutoRetainerMultiMode && ShouldWaitForAutoRetainer())
		{
			Waiting = true;
			_plugin.Ipc.AutoGatherWaiting();
			return;
		}
		if (_wasGatheringSpearfish)
		{
			GatherBuddy.Log.Debug("[AutoGather] Finished spearfishing, updating catches");
			_wasGatheringSpearfish = false;
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(33, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[AutoGather] Was at shadow node: ");
				builder2.AppendFormatted(_wasAtShadowNode);
			}
			logger2.Debug(builder2);
			if (_wasAtShadowNode)
			{
				GatherBuddy.Log.Information("[AutoGather] Finished fishing at shadow node, clearing session data to allow respawn");
				ClearSpearfishingSessionData();
				_wasAtShadowNode = false;
			}
			else
			{
				UpdateSpearfishingCatches();
			}
			_activeItemList.ForceRefresh();
		}
		ActionSequence = null;
		CurrentCollectableRotation = null;
		bool isPathGenerating = IsPathGenerating;
		bool isPathing = IsPathing;
		if (!_advancedUnstuck.Check(CurrentDestination, isPathing))
		{
			StopNavigation();
			AutoStatus = "Advanced unstuck in progress!";
			return;
		}
		if (isPathGenerating)
		{
			AutoStatus = "Generating path...";
			return;
		}
		uint job = Player.Job;
		isEnabled = job - 16 <= 2;
		if (isEnabled && !isPathing && !Dalamud.Conditions[(ConditionFlag)4])
		{
			if (TryUseFoodAndMedicine())
			{
				return;
			}
			if (SpiritbondMax > 0)
			{
				if (Player.Job != 18 || !GatherBuddy.Config.AutoGatherConfig.DeferMateriaExtractionDuringFishingBuffs || (!IsFishing && !HasActiveFishingBuff()))
				{
					Logger log = GatherBuddy.Log;
					Logger logger3 = log;
					Logger.DebugInterpolatedStringHandler builder3 = new Logger.DebugInterpolatedStringHandler(61, 2, log, out isEnabled);
					if (isEnabled)
					{
						builder3.AppendLiteral("[Materia] Triggering extraction. IsGathering=");
						builder3.AppendFormatted(IsGathering);
						builder3.AppendLiteral(", SpiritbondMax=");
						builder3.AppendFormatted(SpiritbondMax);
					}
					logger3.Debug(builder3);
					if (IsGathering)
					{
						QueueQuitFishingTasks();
					}
					DoMateriaExtraction();
				}
				return;
			}
			if (FreeInventorySlots < 20 && HasReducibleItems())
			{
				if (Player.Job != 18 || !GatherBuddy.Config.AutoGatherConfig.DeferReductionDuringFishingBuffs || (!IsFishing && !HasActiveFishingBuff()))
				{
					ReduceItems(GatherBuddy.Config.AutoGatherConfig.AlwaysReduceAllItems);
				}
				return;
			}
		}
		if (TryUseAetherCannon())
		{
			return;
		}
		GatherTarget next = _activeItemList.GetNextOrDefault();
		if (next.Fish != null)
		{
			if (!GatherBuddy.Config.AutoGatherConfig.FishDataCollection)
			{
				Communicator.PrintError("You have fish on your auto-gather list but you have not opted in to fishing data collection. Auto-gather cannot continue. Please enable fishing data collection in your configuration options or remove fish from your auto-gather lists.");
				AbortAutoGather();
				return;
			}
			if (!AutoHook.Enabled)
			{
				Communicator.PrintError("[GatherBuddyReborn] You have fish on your auto-gather list but AutoHook is not installed or enabled. Auto-gather cannot continue. Please install and enable AutoHook or remove fish from your auto-gather lists.");
				AbortAutoGather();
				return;
			}
		}
		if (Diadem.IsInside && GatherBuddy.Config.AutoGatherConfig.DiademFarmCloudedNodes && _activeItemList.IsCloudedNodeConsumed)
		{
			byte currentWeather = EnhancedCurrentWeather.GetCurrentWeatherId();
			if (_activeItemList.Any(delegate(GatherTarget x)
			{
				GatheringNode? node2 = x.Node;
				return node2 != null && node2.NodeType == NodeType.Clouded && x.Node.UmbralWeather.Id == currentWeather;
			}))
			{
				GatherBuddy.Log.Information("[Umbral] Gathered umbral node - leaving Diadem to reset session");
				StopNavigation();
				LeaveTheDiadem();
				return;
			}
		}
		if (next == default(GatherTarget))
		{
			if (!_activeItemList.HasItemsToGather)
			{
				AbortAutoGather();
				return;
			}
			CollectableManager collectableManager2 = GatherBuddy.CollectableManager;
			if (collectableManager2 != null && collectableManager2.IsRunning)
			{
				AutoStatus = "Turning in collectables...";
				return;
			}
			if (HasCollectables())
			{
				AutoStatus = "Turning in collectables...";
				GatherBuddy.CollectableManager?.Start();
				return;
			}
			bool flag4 = false;
			if (GatherBuddy.Config.AutoGatherConfig.TeleportToNextNode)
			{
				GatherTarget gatherTarget = _activeItemList.PeekNextTimed();
				flag4 = gatherTarget != default(GatherTarget);
				if (flag4 && gatherTarget.Location.Territory.Id != territoryType)
				{
					next = gatherTarget;
				}
			}
			if (!flag4 && GatherBuddy.Config.AutoGatherConfig.GoHomeWhenIdle && GoHome())
			{
				return;
			}
			if (HasReducibleItems())
			{
				if (Player.Job == 18)
				{
					if (GatherBuddy.Config.AutoGatherConfig.DeferReductionDuringFishingBuffs && (IsFishing || HasActiveFishingBuff()))
					{
						return;
					}
					if (IsGathering)
					{
						QueueQuitFishingTasks();
						return;
					}
					if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
					{
						TaskManager.Enqueue(delegate
						{
							AutoHook.SetPluginState?.Invoke(obj: false);
							AutoHook.SetAutoStartFishing?.Invoke(obj: false);
						});
					}
					ReduceItems(reduceAll: true, delegate
					{
						if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
						{
							AutoHook.SetPluginState?.Invoke(obj: true);
							AutoHook.SetAutoStartFishing?.Invoke(obj: true);
						}
					});
				}
				else
				{
					ReduceItems(reduceAll: true);
				}
				return;
			}
			if (next == default(GatherTarget))
			{
				if (!Waiting)
				{
					Waiting = true;
					_plugin.Ipc.AutoGatherWaiting();
				}
				AutoStatus = "No available items to gather";
				return;
			}
		}
		Waiting = false;
		Item itemData = next.Item.ItemData;
		if (((Item)(ref itemData)).IsCollectable && !CheckCollectablesUnlocked(next.Location.GatheringType.ToGroup()))
		{
			AbortAutoGather();
		}
		else
		{
			if (RepairIfNeeded())
			{
				return;
			}
			CollectableManager collectableManager3 = GatherBuddy.CollectableManager;
			if (collectableManager3 != null && collectableManager3.IsRunning)
			{
				AutoStatus = "Turning in collectables...";
				return;
			}
			if (HasCollectables())
			{
				AutoStatus = "Turning in collectables...";
				GatherBuddy.CollectableManager?.Start();
				return;
			}
			if (!GatherBuddy.Config.AutoGatherConfig.UseNavigation)
			{
				AutoStatus = "Waiting for Gathering Point... (No Nav Mode)";
				return;
			}
			ushort num = territoryType;
			uint targetTerritoryId = next.Location.Territory.Id;
			PlaceName value3;
			if (((num == 129 && targetTerritoryId == 128) || (num == 128 && targetTerritoryId == 129) || (num == 132 && targetTerritoryId == 133) || (num == 133 && targetTerritoryId == 132) || (num == 130 && targetTerritoryId == 131) || (num == 131 && targetTerritoryId == 130)) && Lifestream.Enabled)
			{
				if (Lifestream.IsBusy())
				{
					return;
				}
				if (Dalamud.Conditions[(ConditionFlag)6])
				{
					AutoStatus = "Closing gathering window before teleport...";
					CloseGatheringAddons();
					return;
				}
				AutoStatus = "Using aethernet...";
				StopNavigation();
				string name = string.Empty;
				ExcelSheet<TerritoryType> excelSheet = Dalamud.GameData.GetExcelSheet<TerritoryType>((ClientLanguage?)null, (string)null);
				ExcelSheet<Aetheryte> excelSheet2 = Dalamud.GameData.GetExcelSheet<Aetheryte>((ClientLanguage?)null, (string)null);
				TerritoryType row = excelSheet.GetRow(targetTerritoryId);
				Aetheryte val2 = ((IEnumerable<Aetheryte>)excelSheet2).FirstOrDefault((Func<Aetheryte, bool>)((Aetheryte a) => ((Aetheryte)(ref a)).Territory.RowId == targetTerritoryId && !((Aetheryte)(ref a)).IsAetheryte && ((Aetheryte)(ref a)).AethernetName.RowId != 0));
				if (((Aetheryte)(ref val2)).RowId != 0)
				{
					value3 = ((Aetheryte)(ref val2)).AethernetName.Value;
					name = ((object)((PlaceName)(ref value3)).Name/*cast due to .constrained prefix*/).ToString();
				}
				else
				{
					value3 = ((TerritoryType)(ref row)).PlaceName.Value;
					name = ((object)((PlaceName)(ref value3)).Name/*cast due to .constrained prefix*/).ToString();
				}
				TaskManager.Enqueue(() => Lifestream.AethernetTeleport(name));
				TaskManager.DelayNext(1000);
				TaskManager.Enqueue(() => GenericHelpers.IsScreenReady());
				return;
			}
			bool flag5;
			if (((ReadOnlySpan<uint>)new uint[5] { 339u, 340u, 341u, 649u, 641u }).Contains(targetTerritoryId) && Lifestream.Enabled)
			{
				isEnabled = num == 129 && targetTerritoryId == 339;
				if (!isEnabled)
				{
					flag5 = (uint)(num - 130) <= 1u;
					isEnabled = flag5 && targetTerritoryId == 341;
				}
				if (isEnabled || (num == 132 && targetTerritoryId == 340) || (num == 418 && targetTerritoryId == 649) || (num == 628 && targetTerritoryId == 641))
				{
					if (Lifestream.IsBusy())
					{
						return;
					}
					if (IsFishing)
					{
						if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
						{
							AutoHook.SetPluginState?.Invoke(obj: false);
							AutoHook.SetAutoStartFishing?.Invoke(obj: false);
						}
						AutoStatus = "Closing fishing before teleport...";
						QueueQuitFishingTasks();
						return;
					}
					if (Dalamud.Conditions[(ConditionFlag)6])
					{
						AutoStatus = "Closing gathering window before teleport...";
						CloseGatheringAddons();
						return;
					}
					AutoStatus = "Teleporting to housing ward...";
					StopNavigation();
					string wardCommand = targetTerritoryId switch
					{
						339u => "mist 1 1", 
						341u => "goblet 1 1", 
						340u => "lavender 1 1", 
						649u => "empyreum 1 1", 
						641u => "shirogane 1 1", 
						_ => "", 
					};
					if (!string.IsNullOrEmpty(wardCommand))
					{
						TaskManager.Enqueue(delegate
						{
							Lifestream.ExecuteCommand(wardCommand);
						});
						TaskManager.DelayNext(1000);
						TaskManager.Enqueue(() => GenericHelpers.IsScreenReady());
					}
					return;
				}
			}
			if (num == 478 && next.Location.Territory.Id == 399)
			{
				IGameObject val3 = (from x in (IEnumerable<IGameObject>)Dalamud.Objects
					where (int)x.ObjectKind == 5 && x.IsTargetable
					orderby x.Position.DistanceToPlayer()
					select x).FirstOrDefault();
				if (val3 != null)
				{
					if (val3.Position.DistanceToPlayer() > 10f)
					{
						AutoStatus = "Moving to aetheryte...";
						if (!isPathing && !isPathGenerating)
						{
							Navigate(val3.Position, shouldFly: false);
						}
					}
					else
					{
						if (Lifestream.IsBusy())
						{
							return;
						}
						if (Dalamud.Conditions[(ConditionFlag)6])
						{
							AutoStatus = "Closing gathering window before teleport...";
							CloseGatheringAddons();
							return;
						}
						AutoStatus = "Teleporting...";
						StopNavigation();
						uint num2 = ((next.Location.DefaultXCoord < 2000) ? 91u : 92u);
						Aetheryte row2 = Dalamud.GameData.GetExcelSheet<Aetheryte>((ClientLanguage?)null, (string)null).GetRow(num2);
						value3 = ((Aetheryte)(ref row2)).AethernetName.Value;
						string name2 = ((object)((PlaceName)(ref value3)).Name/*cast due to .constrained prefix*/).ToString();
						TaskManager.Enqueue(() => Lifestream.AethernetTeleport(name2));
						TaskManager.DelayNext(1000);
						TaskManager.Enqueue(() => GenericHelpers.IsScreenReady());
					}
					return;
				}
			}
			if (num == 886 && next.Location.Territory.Id == Diadem.Territory.Id)
			{
				if (JobAsGatheringType == GatheringType.Unknown)
				{
					GatheringType job2 = next.Location.GatheringType.ToGroup();
					if (!ChangeGearSet(job2, 2400))
					{
						AbortAutoGather();
					}
					return;
				}
				IGameObject dutyNpc = ((IEnumerable<IGameObject>)Dalamud.Objects).FirstOrDefault((Func<IGameObject, bool>)((IGameObject o) => o.BaseId == 1031694));
				AtkUnitBasePtr addonByName = Dalamud.GameGui.GetAddonByName("SelectString", 1);
				AtkUnitBasePtr addonByName2 = Dalamud.GameGui.GetAddonByName("Talk", 1);
				AtkUnitBasePtr addonByName3 = Dalamud.GameGui.GetAddonByName("SelectYesno", 1);
				AtkUnitBasePtr addonByName4 = Dalamud.GameGui.GetAddonByName("ContentsFinderConfirm", 1);
				Logger log = GatherBuddy.Log;
				Logger logger4 = log;
				Logger.VerboseInterpolatedStringHandler builder4 = new Logger.VerboseInterpolatedStringHandler(14, 4, log, out isEnabled);
				if (isEnabled)
				{
					builder4.AppendLiteral("Addons: ");
					builder4.AppendFormatted<AtkUnitBasePtr>(addonByName);
					builder4.AppendLiteral(", ");
					builder4.AppendFormatted<AtkUnitBasePtr>(addonByName2);
					builder4.AppendLiteral(", ");
					builder4.AppendFormatted<AtkUnitBasePtr>(addonByName3);
					builder4.AppendLiteral(", ");
					builder4.AppendFormatted<AtkUnitBasePtr>(addonByName4);
				}
				logger4.Verbose(builder4);
				if (dutyNpc != null && dutyNpc.Position.DistanceToPlayer() > 3f)
				{
					AutoStatus = "Moving to Diadem NPC...";
					Vector3 valueOrDefault4 = VNavmesh.Query.Mesh.NearestPoint(dutyNpc.Position, 10f, 10000f).GetValueOrDefault(dutyNpc.Position);
					if (CurrentDestination != valueOrDefault4 || (!isPathing && !isPathGenerating))
					{
						Navigate(valueOrDefault4, shouldFly: false);
					}
					return;
				}
				if (dutyNpc != null)
				{
					if (!Dalamud.Conditions[(ConditionFlag)32])
					{
						if ((long)(nint)AtkUnitBasePtr.op_Implicit(addonByName4) > 0L)
						{
							new AddonMaster.ContentsFinderConfirm(AtkUnitBasePtr.op_Implicit(addonByName4)).Commence();
							TaskManager.DelayNext(500);
							TaskManager.Enqueue(() => _diademQueuingInProgress = false);
							TaskManager.Enqueue(() => Dalamud.Conditions[(ConditionFlag)34]);
							return;
						}
						if (addonByName4 == AtkUnitBasePtr.op_Implicit((IntPtr)IntPtr.Zero) && addonByName == AtkUnitBasePtr.op_Implicit((IntPtr)IntPtr.Zero) && addonByName3 == AtkUnitBasePtr.op_Implicit((IntPtr)IntPtr.Zero))
						{
							TargetSystem* targetSystem = TargetSystem.Instance();
							if (targetSystem != null)
							{
								TaskManager.Enqueue((Action)StopNavigation, (string?)null);
								TaskManager.Enqueue(delegate
								{
									((TargetSystem)targetSystem).OpenObjectInteraction((GameObject*)dutyNpc.Address);
								});
								TaskManager.Enqueue(() => Dalamud.Conditions[(ConditionFlag)32]);
								TaskManager.Enqueue(() => _diademQueuingInProgress = true);
							}
							return;
						}
					}
					else
					{
						if ((long)(nint)AtkUnitBasePtr.op_Implicit(addonByName) > 0L)
						{
							AddonMaster.SelectString select = new AddonMaster.SelectString(AtkUnitBasePtr.op_Implicit(addonByName));
							TaskManager.Enqueue(delegate
							{
								select.Entries[0].Select();
							});
							return;
						}
						if ((long)(nint)AtkUnitBasePtr.op_Implicit(addonByName3) > 0L)
						{
							AddonMaster.SelectYesno selectYesno = new AddonMaster.SelectYesno(AtkUnitBasePtr.op_Implicit(addonByName3));
							TaskManager.Enqueue((Action)selectYesno.Yes, (string?)null);
							TaskManager.DelayNext(5000);
							return;
						}
						if ((long)(nint)AtkUnitBasePtr.op_Implicit(addonByName2) > 0L)
						{
							AddonMaster.Talk talk = new AddonMaster.Talk(AtkUnitBasePtr.op_Implicit(addonByName2));
							TaskManager.Enqueue((Action)talk.Click, (string?)null);
							return;
						}
					}
				}
			}
			if (num != Diadem.Territory.Id && num != 886 && next.Location.Territory == Diadem.Territory && Lifestream.Enabled)
			{
				if (!Lifestream.IsBusy())
				{
					AutoStatus = "Teleporting...";
					StopNavigation();
					TaskManager.Enqueue(delegate
					{
						Lifestream.ExecuteCommand("firmament");
					});
					TaskManager.Enqueue(() => !Lifestream.IsBusy(), 30000);
				}
				return;
			}
			(uint, uint) tuple = ForcedAetherytes.ZonesWithoutAetherytes.FirstOrDefault(((uint ZoneId, uint AetheryteId) z) => z.ZoneId == next.Location.Territory.Id);
			if (tuple.Item1 != 0 && GatherBuddy.GameData.Aetherytes[tuple.Item2].Territory.Id == num)
			{
				if ((num == 478 || num == 129 || num == 128 || num == 132 || num == 133 || num == 130 || num == 131) && !Lifestream.Enabled)
				{
					AutoStatus = "Install Lifestream or teleport to " + next.Location.Territory.Name + " manually";
				}
				else
				{
					AutoStatus = "Manual teleporting required";
				}
				return;
			}
			if (((ReadOnlySpan<uint>)new uint[5] { 339u, 340u, 341u, 649u, 641u }).Contains(targetTerritoryId) && !Lifestream.Enabled)
			{
				AutoStatus = "Install Lifestream to access housing wards";
				return;
			}
			if (Lifestream.Enabled)
			{
				Lifestream.Abort();
			}
			WentHome = false;
			isEnabled = (uint)(num - 128) <= 1u;
			flag5 = isEnabled;
			if (flag5)
			{
				job = targetTerritoryId;
				bool flag6 = job - 128 <= 1;
				flag5 = flag6;
			}
			bool flag7 = flag5;
			if (!flag7)
			{
				bool flag6 = (uint)(num - 132) <= 1u;
				bool flag8 = flag6;
				if (flag8)
				{
					job = targetTerritoryId;
					bool flag9 = job - 132 <= 1;
					flag8 = flag9;
				}
				flag7 = flag8;
			}
			bool flag10 = flag7;
			if (!flag10)
			{
				bool flag8 = (uint)(num - 130) <= 1u;
				bool flag6 = flag8;
				if (flag6)
				{
					job = targetTerritoryId;
					bool flag9 = job - 130 <= 1;
					flag6 = flag9;
				}
				flag10 = flag6;
			}
			bool flag11 = flag10;
			if (next.Location.Territory.Id != num && !flag11)
			{
				if (Dalamud.Conditions[(ConditionFlag)34] && !Diadem.IsInside)
				{
					AutoStatus = "Can not teleport when bound by duty";
					return;
				}
				if (Diadem.IsInside)
				{
					LeaveTheDiadem();
					return;
				}
				if (Dalamud.Conditions[(ConditionFlag)6] || Dalamud.Conditions[(ConditionFlag)42] || Dalamud.Conditions[(ConditionFlag)25] || Dalamud.Conditions[(ConditionFlag)43] || Dalamud.Conditions[(ConditionFlag)27] || Dalamud.Conditions[(ConditionFlag)64] || Dalamud.Conditions[(ConditionFlag)71])
				{
					AutoStatus = "Waiting for current action to complete before teleport...";
					return;
				}
				if (TaskManager.IsBusy)
				{
					AutoStatus = "Waiting for current tasks to complete before teleport...";
					return;
				}
				if (Environment.TickCount64 - _lastNodeInteractionTime < 5000)
				{
					AutoStatus = "Waiting after recent node interaction before teleport...";
					return;
				}
				AutoStatus = "Teleporting...";
				StopNavigation();
				if (!MoveToTerritory(next.Location))
				{
					AbortAutoGather();
				}
				return;
			}
			GatheringType gatheringType = next.Location.GatheringType.ToGroup();
			ConfigPreset config = MatchConfigPreset(next.Gatherable);
			if (DoUseConsumablesWithoutCastTime(config))
			{
				return;
			}
			if (JobAsGatheringType != gatheringType)
			{
				if (!ChangeGearSet(gatheringType, 2400))
				{
					AbortAutoGather();
				}
			}
			else if (next.Fish != null)
			{
				FishingSpot? fishingSpot2 = next.FishingSpot;
				if (fishingSpot2 != null && fishingSpot2.Spearfishing)
				{
					DoNodeMovement(next, config);
				}
				else
				{
					DoFishMovement(next);
				}
			}
			else if (next.Gatherable != null)
			{
				DoNodeMovement(next, config);
			}
			else
			{
				AutoStatus = "Fell out of control loop unexpectedly. Please report this error.";
			}
		}
	}

	private unsafe void DoFishMovement(GatherTarget next)
	{
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e7: Unknown result type (might be due to invalid IL or missing references)
		GatherTarget fish = next;
		_ = Dalamud.ClientState.TerritoryType;
		_ = IsPathGenerating;
		_ = IsPathing;
		bool isEnabled;
		if (!FishingSpotData.TryGetValue(fish, out var fishingSpotData))
		{
			KeyValuePair<GatherTarget, (Vector3, Angle, DateTime)> keyValuePair = FishingSpotData.FirstOrDefault((KeyValuePair<GatherTarget, (Vector3 Position, Angle Rotation, DateTime Expiration)> kvp) => kvp.Key.FishingSpot?.Id == fish.FishingSpot?.Id);
			if (keyValuePair.Key.Fish != null)
			{
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(73, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[AutoGather] Reusing position for same fishing spot (switching from ");
					builder.AppendFormatted(keyValuePair.Key.Fish.Name[GatherBuddy.Language]);
					builder.AppendLiteral(" to ");
					builder.AppendFormatted(fish.Fish.Name[GatherBuddy.Language]);
					builder.AppendLiteral(")");
				}
				logger.Information(builder);
				FishingSpotData.Add(fish, keyValuePair.Value);
				if (IsFishing)
				{
					if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
					{
						AutoHook.SetPluginState?.Invoke(obj: false);
						AutoHook.SetAutoStartFishing?.Invoke(obj: false);
					}
					AutoStatus = "Stopping fishing to change target...";
					QueueQuitFishingTasks();
				}
			}
			else if (IsFishing)
			{
				if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
				{
					AutoHook.SetPluginState?.Invoke(obj: false);
					AutoHook.SetAutoStartFishing?.Invoke(obj: false);
				}
				AutoStatus = "Stopping fishing to change target...";
				QueueQuitFishingTasks();
			}
			else
			{
				(Vector3, Angle)? positionForFishingSpot = _plugin.FishRecorder.GetPositionForFishingSpot(fish.FishingSpot);
				if (!positionForFishingSpot.HasValue)
				{
					Communicator.PrintError($"No position data for fishing spot {fish.FishingSpot.Name}. Auto-Fishing cannot continue. Please, manually fish at least once at {fish.FishingSpot.Name} so GBR can know its location.");
					AbortAutoGather();
				}
				else
				{
					FishingSpotData.Add(fish, (positionForFishingSpot.Value.Item1, positionForFishingSpot.Value.Item2, DateTime.MaxValue));
				}
			}
			return;
		}
		if (next.Fish.UmbralWeather.IsUmbral)
		{
			byte currentWeatherId = EnhancedCurrentWeather.GetCurrentWeatherId();
			if (next.Fish.UmbralWeather.Id != currentWeatherId)
			{
				if (IsGathering)
				{
					if (IsFishing && AutoHook.Enabled)
					{
						AutoHook.SetAutoStartFishing(obj: false);
						return;
					}
					CleanupAutoHook();
					QueueQuitFishingTasks();
				}
				else
				{
					AutoStatus = "Waiting for correct Umbral weather";
				}
				return;
			}
		}
		if (IsFishing)
		{
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(96, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[AutoGather] IsFishing block entered, timer will be checked. MaxFishingSpotMinutes=");
				builder2.AppendFormatted(GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes);
				builder2.AppendLiteral(", Expiration=");
				builder2.AppendFormatted(fishingSpotData.Expiration);
			}
			logger2.Debug(builder2);
			if (_fishWaryDetected)
			{
				_fishWaryDetected = false;
				_processingFishingToast = true;
				GatherBuddy.Log.Information("[AutoGather] Fish wary warning - doing simple relocation (not counted toward amiss)...");
				Vector3 item = fishingSpotData.Position;
				(Vector3, Angle)? positionForFishingSpot2 = _plugin.FishRecorder.GetPositionForFishingSpot(fish.FishingSpot, item, 10f);
				if (positionForFishingSpot2.HasValue)
				{
					Vector3 item2 = positionForFishingSpot2.Value.Item1;
					Angle item3 = positionForFishingSpot2.Value.Item2;
					float t = Vector3.Distance(item2, item);
					log = GatherBuddy.Log;
					Logger logger3 = log;
					Logger.InformationInterpolatedStringHandler builder3 = new Logger.InformationInterpolatedStringHandler(45, 3, log, out isEnabled);
					if (isEnabled)
					{
						builder3.AppendLiteral("[AutoGather] Wary relocation: ");
						builder3.AppendFormatted(item);
						builder3.AppendLiteral(" → ");
						builder3.AppendFormatted(item2);
						builder3.AppendLiteral(", distance=");
						builder3.AppendFormatted(t);
						builder3.AppendLiteral("y");
					}
					logger3.Information(builder3);
					FishingSpotData[fish] = (item2, item3, DateTime.MaxValue);
					if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
					{
						AutoHook.SetPluginState?.Invoke(obj: false);
						AutoHook.SetAutoStartFishing?.Invoke(obj: false);
					}
					AutoStatus = "Fish wary - relocating...";
					QueueQuitFishingTasks();
					TaskManager.Enqueue(delegate
					{
						_processingFishingToast = false;
						GatherBuddy.Log.Debug("[AutoGather] Wary processing complete, ready for new toasts.");
						return true;
					});
				}
				else
				{
					_processingFishingToast = false;
					GatherBuddy.Log.Warning("[AutoGather] No alternate position for wary relocation, continuing...");
				}
			}
			else if (_fishDetectedPlayer)
			{
				_fishDetectedPlayer = false;
				_processingFishingToast = true;
				if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
				{
					AutoHook.SetPluginState?.Invoke(obj: false);
					AutoHook.SetAutoStartFishing?.Invoke(obj: false);
				}
				if (_consecutiveAmissCount == 1)
				{
					GatherBuddy.Log.Warning("[AutoGather] First amiss detection - relocating within spot...");
					Vector3 item4 = fishingSpotData.Position;
					(Vector3, Angle)? positionForFishingSpot3 = _plugin.FishRecorder.GetPositionForFishingSpot(fish.FishingSpot, item4, 10f);
					if (!positionForFishingSpot3.HasValue)
					{
						_processingFishingToast = false;
						Communicator.PrintError("No alternate position data for fishing spot " + fish.FishingSpot.Name + ". Auto-Fishing cannot continue.");
						AbortAutoGather();
						return;
					}
					Vector3 item5 = positionForFishingSpot3.Value.Item1;
					Angle item6 = positionForFishingSpot3.Value.Item2;
					float t2 = Vector3.Distance(item5, item4);
					log = GatherBuddy.Log;
					Logger logger4 = log;
					Logger.InformationInterpolatedStringHandler builder4 = new Logger.InformationInterpolatedStringHandler(55, 4, log, out isEnabled);
					if (isEnabled)
					{
						builder4.AppendLiteral("[AutoGather] Relocating within '");
						builder4.AppendFormatted(fish.FishingSpot.Name);
						builder4.AppendLiteral("' ");
						builder4.AppendLiteral("from ");
						builder4.AppendFormatted(item4);
						builder4.AppendLiteral(" to ");
						builder4.AppendFormatted(item5);
						builder4.AppendLiteral(", distance=");
						builder4.AppendFormatted(t2);
						builder4.AppendLiteral("y");
					}
					logger4.Information(builder4);
					FishingSpotData[fish] = (item5, item6, DateTime.MaxValue);
					AutoStatus = "Fish detected! Relocating and waiting...";
					QueueQuitFishingTasks();
					TaskManager.DelayNext(30000);
					TaskManager.Enqueue(delegate
					{
						_processingFishingToast = false;
						GatherBuddy.Log.Information("[AutoGather] Wait complete, resuming fishing...");
						return true;
					});
					return;
				}
				log = GatherBuddy.Log;
				Logger logger5 = log;
				Logger.WarningInterpolatedStringHandler builder5 = new Logger.WarningInterpolatedStringHandler(83, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder5.AppendLiteral("[AutoGather] Persistent amiss (count: ");
					builder5.AppendFormatted(_consecutiveAmissCount);
					builder5.AppendLiteral(") - teleporting out of zone to clear state...");
				}
				logger5.Warning(builder5);
				AutoStatus = "Persistent amiss! Teleporting out to clear...";
				QueueQuitFishingTasks();
				TaskManager.Enqueue(delegate
				{
					if (GoHome())
					{
						GatherBuddy.Log.Information("[AutoGather] Teleported home. Waiting before returning to fishing spot...");
					}
					else
					{
						GatherBuddy.Log.Warning("[AutoGather] Could not teleport home (Lifestream not available?). Waiting at current location...");
					}
					return true;
				});
				TaskManager.DelayNext(10000);
				TaskManager.Enqueue(delegate
				{
					_consecutiveAmissCount = 0;
					_processingFishingToast = false;
					WentHome = false;
					GatherBuddy.Log.Information("[AutoGather] Amiss cleared by zone teleport. Returning to fishing spot...");
					AutoStatus = "Returning to fishing spot...";
					return true;
				});
			}
			else if (GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes > 0 && fishingSpotData.Expiration < DateTime.Now)
			{
				log = GatherBuddy.Log;
				Logger logger6 = log;
				Logger.InformationInterpolatedStringHandler builder6 = new Logger.InformationInterpolatedStringHandler(65, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder6.AppendLiteral("[AutoGather] Fishing spot timer expired (");
					builder6.AppendFormatted(GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes);
					builder6.AppendLiteral(" minutes), relocating...");
				}
				logger6.Information(builder6);
				Vector3 item7 = fishingSpotData.Position;
				(Vector3, Angle)? positionForFishingSpot4 = _plugin.FishRecorder.GetPositionForFishingSpot(fish.FishingSpot, item7, 10f);
				if (!positionForFishingSpot4.HasValue)
				{
					Communicator.PrintError("No alternate position data for fishing spot " + fish.FishingSpot.Name + ". Auto-Fishing cannot continue.");
					AbortAutoGather();
					return;
				}
				Vector3 item8 = positionForFishingSpot4.Value.Item1;
				Angle item9 = positionForFishingSpot4.Value.Item2;
				float t3 = Vector3.Distance(item8, item7);
				log = GatherBuddy.Log;
				Logger logger7 = log;
				Logger.DebugInterpolatedStringHandler builder7 = new Logger.DebugInterpolatedStringHandler(64, 4, log, out isEnabled);
				if (isEnabled)
				{
					builder7.AppendLiteral("[AutoGather] Relocating fishing spot for '");
					builder7.AppendFormatted(fish.FishingSpot.Name);
					builder7.AppendLiteral("' ");
					builder7.AppendLiteral("from ");
					builder7.AppendFormatted(item7);
					builder7.AppendLiteral(" to ");
					builder7.AppendFormatted(item8);
					builder7.AppendLiteral(", distance=");
					builder7.AppendFormatted(t3);
				}
				logger7.Debug(builder7);
				FishingSpotData[fish] = (item8, item9, DateTime.MaxValue);
				if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
				{
					AutoHook.SetPluginState?.Invoke(obj: false);
					AutoHook.SetAutoStartFishing?.Invoke(obj: false);
				}
				AutoStatus = "Stopping fishing to relocate to new spot...";
				QueueQuitFishingTasks();
			}
			else
			{
				DoFishingTasks(next);
			}
			return;
		}
		if (GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes > 0 && fishingSpotData.Expiration < DateTime.Now)
		{
			GatherBuddy.Log.Debug("[AutoGather] Time for a new fishing spot!");
			Vector3 item10 = fishingSpotData.Position;
			(Vector3, Angle)? positionForFishingSpot5 = _plugin.FishRecorder.GetPositionForFishingSpot(fish.FishingSpot, item10, 10f);
			if (!positionForFishingSpot5.HasValue)
			{
				Communicator.PrintError("No alternate position data for fishing spot " + fish.FishingSpot.Name + ". Auto-Fishing cannot continue.");
				AbortAutoGather();
				return;
			}
			Vector3 item11 = positionForFishingSpot5.Value.Item1;
			Angle item12 = positionForFishingSpot5.Value.Item2;
			float t4 = Vector3.Distance(item11, item10);
			Logger log = GatherBuddy.Log;
			Logger logger8 = log;
			Logger.DebugInterpolatedStringHandler builder8 = new Logger.DebugInterpolatedStringHandler(64, 4, log, out isEnabled);
			if (isEnabled)
			{
				builder8.AppendLiteral("[AutoGather] Relocating fishing spot for '");
				builder8.AppendFormatted(fish.FishingSpot.Name);
				builder8.AppendLiteral("' ");
				builder8.AppendLiteral("from ");
				builder8.AppendFormatted(item10);
				builder8.AppendLiteral(" to ");
				builder8.AppendFormatted(item11);
				builder8.AppendLiteral(", distance=");
				builder8.AppendFormatted(t4);
			}
			logger8.Debug(builder8);
			FishingSpotData[fish] = (item11, item12, DateTime.MaxValue);
			AutoStatus = "Moving to new fishing spot...";
			MoveToFishingSpot(item11, item12);
			return;
		}
		if (Vector3.Distance(fishingSpotData.Position, Player.Position) < 1f)
		{
			if (Dalamud.Conditions[(ConditionFlag)4])
			{
				if (!_fishingSpotDismountAttempts.TryGetValue(fishingSpotData.Position, out var value))
				{
					_fishingSpotDismountAttempts[fishingSpotData.Position] = DateTime.Now;
				}
				else if ((DateTime.Now - value).TotalSeconds > 5.0)
				{
					GatherBuddy.Log.Warning("[AutoGather] Failed to dismount at fishing spot for 5+ seconds, forcing unstuck to find landable spot");
					_fishingSpotDismountAttempts.Remove(fishingSpotData.Position);
					_advancedUnstuck.ForceFishing();
					AutoStatus = "Can't land here, finding landable spot...";
					return;
				}
				EnqueueDismount();
				AutoStatus = "Dismounting...";
				return;
			}
			if (_fishingSpotDismountAttempts.ContainsKey(fishingSpotData.Position))
			{
				_fishingSpotDismountAttempts.Remove(fishingSpotData.Position);
			}
			if (new Angle(Player.Rotation) != fishingSpotData.Rotation)
			{
				TaskManager.Enqueue(delegate
				{
					SetRotation(fishingSpotData.Rotation);
				});
				_fishingSpotArrivalTime.Remove(fish);
				AutoStatus = "Adjusting rotation...";
				return;
			}
			if (TaskManager.IsBusy)
			{
				AutoStatus = "Waiting for rotation...";
				return;
			}
			if (!_fishingSpotArrivalTime.ContainsKey(fish))
			{
				_fishingSpotArrivalTime[fish] = DateTime.Now;
			}
			double totalSeconds = (DateTime.Now - _fishingSpotArrivalTime[fish]).TotalSeconds;
			if (totalSeconds < 1.0)
			{
				AutoStatus = $"Waiting to check Cast ({1.0 - totalSeconds:F1}s)...";
				return;
			}
			if (fishingSpotData.Expiration == DateTime.MaxValue && GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes > 0)
			{
				DateTime item13 = DateTime.Now.AddMinutes(GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes);
				FishingSpotData[fish] = (fishingSpotData.Position, fishingSpotData.Rotation, item13);
				Logger log = GatherBuddy.Log;
				Logger logger9 = log;
				Logger.InformationInterpolatedStringHandler builder9 = new Logger.InformationInterpolatedStringHandler(49, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder9.AppendLiteral("[AutoGather] Started fishing spot timer: ");
					builder9.AppendFormatted(GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes);
					builder9.AppendLiteral(" minutes");
				}
				logger9.Information(builder9);
			}
			else
			{
				Logger log = GatherBuddy.Log;
				Logger logger10 = log;
				Logger.DebugInterpolatedStringHandler builder10 = new Logger.DebugInterpolatedStringHandler(34, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder10.AppendLiteral("Fishing Spot is valid for ");
					builder10.AppendFormatted((fishingSpotData.Expiration - DateTime.Now).TotalSeconds);
					builder10.AppendLiteral(" seconds");
				}
				logger10.Debug(builder10);
			}
			uint actionStatus = ((ActionManager)ActionManager.Instance()).GetActionStatus((ActionType)1, 289u, 3758096384uL, true, true, (uint*)null);
			if (actionStatus != 0)
			{
				Logger log = GatherBuddy.Log;
				Logger logger11 = log;
				Logger.DebugInterpolatedStringHandler builder11 = new Logger.DebugInterpolatedStringHandler(62, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder11.AppendLiteral("[AutoGather] Cast action status is ");
					builder11.AppendFormatted(actionStatus);
					builder11.AppendLiteral(", checking if jiggle needed");
				}
				logger11.Debug(builder11);
				int valueOrDefault = _jiggleAttempts.GetValueOrDefault(fish, 0);
				if (valueOrDefault >= 3)
				{
					log = GatherBuddy.Log;
					Logger logger12 = log;
					Logger.WarningInterpolatedStringHandler builder12 = new Logger.WarningInterpolatedStringHandler(90, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder12.AppendLiteral("[AutoGather] Failed to find valid fishing position after ");
						builder12.AppendFormatted(valueOrDefault);
						builder12.AppendLiteral(" jiggle attempts, forcing unstuck");
					}
					logger12.Warning(builder12);
					_jiggleAttempts.Remove(fish);
					FishingSpotData.Remove(fish);
					_advancedUnstuck.ForceFishing();
					AutoStatus = "Too many jiggle attempts, finding new spot...";
					return;
				}
				if ((DateTime.Now - _lastJiggleTime).TotalSeconds < 5.0)
				{
					log = GatherBuddy.Log;
					Logger logger13 = log;
					Logger.DebugInterpolatedStringHandler builder13 = new Logger.DebugInterpolatedStringHandler(44, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder13.AppendLiteral("[AutoGather] Jiggle on cooldown, ");
						builder13.AppendFormatted(5.0 - (DateTime.Now - _lastJiggleTime).TotalSeconds, "F0");
						builder13.AppendLiteral("s remaining");
					}
					logger13.Debug(builder13);
					return;
				}
				log = GatherBuddy.Log;
				Logger logger14 = log;
				Logger.InformationInterpolatedStringHandler builder14 = new Logger.InformationInterpolatedStringHandler(85, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder14.AppendLiteral("[AutoGather] Cast unavailable (status: ");
					builder14.AppendFormatted(actionStatus);
					builder14.AppendLiteral("), attempting position adjustment (attempt ");
					builder14.AppendFormatted(valueOrDefault + 1);
					builder14.AppendLiteral("/3)");
				}
				logger14.Information(builder14);
				Angle item14 = fishingSpotData.Rotation;
				Vector3 vector = new Vector3((float)Math.Sin(Player.Rotation), 0f, (float)Math.Cos(Player.Rotation));
				float num = 1f;
				Vector3 arg = Player.Position + vector * num;
				Vector3? vector2 = VNavmesh.Query.Mesh.NearestPoint(arg, 0.5f, 1f);
				if (vector2.HasValue)
				{
					Vector3 value2 = vector2.Value;
					log = GatherBuddy.Log;
					Logger logger15 = log;
					Logger.InformationInterpolatedStringHandler builder15 = new Logger.InformationInterpolatedStringHandler(49, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder15.AppendLiteral("[AutoGather] Moving ");
						builder15.AppendFormatted(num, "F1");
						builder15.AppendLiteral("y forward in facing direction");
					}
					logger15.Information(builder15);
					_jiggleAttempts[fish] = valueOrDefault + 1;
					FishingSpotData[fish] = (value2, item14, fishingSpotData.Expiration);
					_lastJiggleTime = DateTime.Now;
					AutoStatus = "Adjusting position for Cast...";
					MoveToFishingSpot(value2, item14);
				}
				else
				{
					GatherBuddy.Log.Warning("[AutoGather] Could not find valid adjustment position on navmesh");
					_jiggleAttempts[fish] = valueOrDefault + 1;
					_lastJiggleTime = DateTime.Now;
				}
			}
			else
			{
				if (_jiggleAttempts.ContainsKey(fish))
				{
					GatherBuddy.Log.Information("[AutoGather] Cast now available after jiggle, clearing attempt counter");
					_jiggleAttempts.Remove(fish);
				}
				StopNavigation();
				AutoStatus = "Fishing...";
				DoFishingTasks(next);
			}
			return;
		}
		AutoStatus = "Moving to fishing spot";
		if (CurrentDestination != fishingSpotData.Position)
		{
			StopNavigation();
			bool flag = GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled && (AutoHook.GetAutoStartFishing?.Invoke() ?? false);
			if (IsGathering || IsFishing || flag)
			{
				AutoStatus = "Stopping fishing to change target...";
				QueueQuitFishingTasks();
			}
			else
			{
				MoveToFishingSpot(fishingSpotData.Position, fishingSpotData.Rotation);
			}
		}
	}

	private bool DoNodeMovementDiadem(GatherTarget next, ConfigPreset config)
	{
		Vector3 player = Player.Position;
		if (next.Node.NodeType == NodeType.Clouded)
		{
			byte currentWeatherId = EnhancedCurrentWeather.GetCurrentWeatherId();
			if (next.Node.UmbralWeather.Id != currentWeatherId || _activeItemList.IsCloudedNodeConsumed)
			{
				AutoStatus = "Waiting for correct Umbral weather";
				StopNavigation();
				return true;
			}
			Vector2? flag = TimedNodePosition;
			uint nodeId = next.Node.WorldPositions.Keys.First();
			if (flag.HasValue && Vector2.Distance(flag.Value, player.ToVector2()) < 50f && !((IEnumerable<IGameObject>)Dalamud.Objects).Any((IGameObject o) => (int)o.ObjectKind == 6 && o.IsTargetable && nodeId == o.BaseId))
			{
				GatherBuddy.Log.Warning("Looks like the Clouded node hasn't spawned due to a game bug. Trying to move away.");
				Vector3 item = (from pos in GatherBuddy.GameData.GatheringNodes.Values.Where((GatheringNode n) => n.Territory == Diadem.Territory).SelectMany((GatheringNode n) => n.WorldPositions.Values).SelectMany((List<Vector3> x) => x)
					where Vector2.DistanceSquared(pos.ToVector2(), flag.Value) > 40000f
					select pos).Aggregate((0, Vector3.Zero), ((int Count, Vector3 Item) acc, Vector3 current) => (Count: acc.Count + 1, Item: (Random.Shared.Next(acc.Count + 1) == 0) ? current : acc.Item)).Item;
				Navigate(item, shouldFly: true, direct: true);
				TaskManager.Enqueue(() => !IsPathGenerating);
				TaskManager.Enqueue(() => !((IEnumerable<IGameObject>)Dalamud.Objects).Any((IGameObject o) => (int)o.ObjectKind == 6 && nodeId == o.BaseId) || !IsPathing, 10000);
				TaskManager.Enqueue((Action)StopNavigation, (string?)null);
				AutoStatus = "Trying to reset the bugged Clouded node";
				return true;
			}
			return false;
		}
		if (Diadem.OddlyDelicateItems.Contains(next.Item))
		{
			return false;
		}
		ImmutableArray<uint> path = Diadem.ShortestPaths[JobAsGatheringType];
		if (_diademPathIndex == -1)
		{
			float num = float.PositiveInfinity;
			for (int num2 = 0; num2 < path.Length; num2++)
			{
				if (!_diadem.IsNodeAvailable(path[num2]))
				{
					continue;
				}
				try
				{
					float num3 = Vector3.Distance(player, WorldData.WorldLocationsByNodeId[path[num2]].Where((Vector3 p) => !IsBlacklisted(p)).Average());
					if (num3 + 50f < num)
					{
						num = num3;
						_diademPathIndex = num2;
					}
				}
				catch (InvalidOperationException)
				{
				}
			}
		}
		else
		{
			int diademPathIndex = _diademPathIndex;
			while (!_diadem.IsNodeAvailable(path[_diademPathIndex]) || WorldData.WorldLocationsByNodeId[path[_diademPathIndex]].All(IsBlacklisted))
			{
				_diademPathIndex = (_diademPathIndex + 1) % path.Length;
				if (diademPathIndex == _diademPathIndex)
				{
					AbortAutoGather("All active nodes in The Diadem are blacklisted");
				}
			}
		}
		IGameObject val = ((IEnumerable<IGameObject>)Dalamud.Objects).Where((IGameObject o) => (int)o.ObjectKind == 6 && o.BaseId == path[_diademPathIndex] && o.IsTargetable).FirstOrDefault();
		if (val != null)
		{
			if (IsBlacklisted(val.Position))
			{
				_diademPathIndex = (_diademPathIndex + 1) % path.Length;
			}
			else
			{
				AutoStatus = $"Moving to next Diadem node ({Vector3.Distance(player, val.Position):F0}y)...";
				Vector3 destination = val.Position;
				if (TryWindmireJump(ref destination))
				{
					Navigate(destination, ShouldFly(destination), direct: true, val.BaseId);
				}
				else
				{
					MoveToCloseNode(val, next.Gatherable, config);
				}
			}
		}
		else
		{
			uint num4 = path[_diademPathIndex];
			Vector3 destination2 = WorldData.WorldLocationsByNodeId[num4].OrderBy((Vector3 pos) => Vector3.DistanceSquared(pos, player)).First();
			AutoStatus = $"Moving to next Diadem node ({Vector3.Distance(player, destination2):F0}y)...";
			bool direct = TryWindmireJump(ref destination2);
			Navigate(destination2, ShouldFly(destination2), direct, num4);
		}
		return true;
	}

	private bool TryWindmireJump(ref Vector3 destination)
	{
		if (!GatherBuddy.Config.AutoGatherConfig.DiademWindmireJumps)
		{
			return false;
		}
		Vector3 pos = destination;
		Vector3 player = Player.Position;
		((Vector3 From, Vector3 To) w, float Distance) tuple = Diadem.Windmires.Select(((Vector3 From, Vector3 To) w) => (w: w, Distance: Vector3.Distance(player, w.From) + Vector3.Distance(w.To, pos))).MinBy((((Vector3 From, Vector3 To) w, float Distance) x) => x.Distance);
		Vector3 item = tuple.w.From;
		float item2 = tuple.Distance;
		float num = Vector3.Distance(player, pos);
		if (item2 * 2f < num)
		{
			destination = item;
			return true;
		}
		return false;
	}

	private void DoNodeMovement(GatherTarget next, ConfigPreset config)
	{
		if (Diadem.IsInside)
		{
			if (DoNodeMovementDiadem(next, config))
			{
				return;
			}
			_diademPathIndex = -1;
		}
		List<(uint id, Vector3 Position)> allPositions = (from v in next.Location.WorldPositions.Where<KeyValuePair<uint, List<Vector3>>>((KeyValuePair<uint, List<Vector3>> n) => !VisitedNodes.Contains(n.Key)).SelectMany((KeyValuePair<uint, List<Vector3>> w) => w.Value.Select((Vector3 n) => (id: w.Key, Position: n)))
			where !IsBlacklisted(v.Position)
			select v).ToList();
		List<IGameObject> source = ((IEnumerable<IGameObject>)Dalamud.Objects).Where((IGameObject o) => allPositions.Contains((o.BaseId, o.Position))).ToList();
		IGameObject val = source.Where((IGameObject o) => o.IsTargetable).MinBy((IGameObject o) => Vector3.Distance(Player.Position, o.Position));
		global::GatherBuddy.Classes.Fish? fish = next.Fish;
		bool isEnabled;
		if (fish == null || !fish.IsSpearFish)
		{
			switch (next.Gatherable?.NodeType)
			{
			case NodeType.Unspoiled:
			case NodeType.Legendary:
			case NodeType.Clouded:
				isEnabled = true;
				break;
			default:
				isEnabled = false;
				break;
			}
			bool activateTruth = isEnabled;
			if (ActivateGatheringBuffs(activateTruth))
			{
				return;
			}
		}
		if (val != null)
		{
			AutoStatus = "Moving to node...";
			if (next.Gatherable != null)
			{
				MoveToCloseNode(val, next.Gatherable, config);
			}
			else if (next.Fish != null)
			{
				MoveToCloseSpearfishingNode(val, next.Fish);
			}
			return;
		}
		AutoStatus = "Moving to far node...";
		if (CurrentDestination != default(Vector3) && IsPathing)
		{
			IGameObject val2 = ((IEnumerable<IGameObject>)source).FirstOrDefault((Func<IGameObject, bool>)((IGameObject o) => o.Position == CurrentDestination));
			if (val2 != null && !val2.IsTargetable)
			{
				Logger log = GatherBuddy.Log;
				Logger.VerboseInterpolatedStringHandler builder = new Logger.VerboseInterpolatedStringHandler(38, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Far node is not targetable, distance ");
					builder.AppendFormatted(val2.Position.DistanceToPlayer());
					builder.AppendLiteral(".");
				}
				log.Verbose(builder);
			}
			foreach (var item in allPositions.Where(((uint id, Vector3 Position) o) => o.Position.DistanceToPlayer() < 50f))
			{
				FarNodesSeenSoFar.Add(item.Position);
			}
			if (!(CurrentDestination.DistanceToPlayer() < 50f))
			{
				return;
			}
			GatherBuddy.Log.Verbose("Far node is not targetable, choosing another");
		}
		switch (next.Node?.NodeType)
		{
		case NodeType.Unspoiled:
		case NodeType.Legendary:
		case NodeType.Clouded:
			isEnabled = true;
			break;
		default:
			isEnabled = false;
			break;
		}
		bool flag = isEnabled;
		long num = ((next.Time == TimeInterval.Always) ? 0 : (next.Time.Start - GatherBuddy.Time.ServerTime.AddSeconds(-8L)));
		Vector2? mapMarker = ((flag && num <= 0) ? TimedNodePosition : ((Vector2?)null));
		(uint?, Vector3) tuple2;
		if (flag && ShouldUseFlag)
		{
			if (!mapMarker.HasValue)
			{
				AutoStatus = "Waiting for map marker to show up" + ((num > 0) ? $" (grace period: {num / 1000}s)" : "");
				return;
			}
			(uint, Vector3) tuple = allPositions.DefaultIfEmpty().MinBy(((uint id, Vector3 Position) o) => Vector2.DistanceSquared(mapMarker.Value, o.Position.ToVector2()));
			tuple2 = (tuple.Item1, tuple.Item2);
			if (tuple2.Item2 == default(Vector3) || Vector2.DistanceSquared(mapMarker.Value, tuple2.Item2.ToVector2()) > 100f)
			{
				Vector3 vector = new Vector3(mapMarker.Value.X, 0f, mapMarker.Value.Y);
				tuple2 = (null, VNavmesh.Query.Mesh.NearestPoint(vector, 10f, 10000f) ?? vector);
			}
		}
		else
		{
			(uint, Vector3) tuple = allPositions.Where(((uint id, Vector3 Position) n) => !FarNodesSeenSoFar.Contains(n.Position)).DefaultIfEmpty().MinBy(((uint id, Vector3 Position) v) => Vector2.DistanceSquared(mapMarker ?? Player.Position.ToVector2(), v.Position.ToVector2()));
			tuple2 = (tuple.Item1, tuple.Item2);
			if (tuple2.Item2 == default(Vector3))
			{
				FarNodesSeenSoFar.Clear();
				GatherBuddy.Log.Verbose("Selected node was null and far node filters have been cleared");
				return;
			}
		}
		bool flag2 = Diadem.IsInside && TryWindmireJump(ref tuple2.Item2);
		Navigate(tuple2.Item2, ShouldFly(tuple2.Item2), flag2, flag2 ? ((uint?)null) : tuple2.Item1);
	}

	private unsafe void LeaveTheDiadem()
	{
		TaskManager.Enqueue(delegate
		{
			((AgentInterface)((AgentModule)AgentModule.Instance()).GetAgentByInternalId((AgentId)233)).Show();
		});
		AtkUnitBase* addon;
		TaskManager.Enqueue(delegate
		{
			if (GenericHelpers.TryGetAddonByName("ContentsFinderMenu", out addon) && ((AtkUnitBase)addon).IsReady)
			{
				AtkValue* ptr = (AtkValue*)stackalloc AtkValue[1];
				((AtkUnitBase)addon).FireCallback(1u, ptr, false);
				return true;
			}
			return false;
		}, "Wait for ContentsFinderMenu addon");
		TaskManager.DelayNext(500);
		TaskManager.Enqueue(delegate
		{
			if (GenericHelpers.TryGetAddonByName("SelectYesno", out addon) && ((AtkUnitBase)addon).IsReady)
			{
				new AddonMaster.SelectYesno((nint)addon).Yes();
			}
		});
		TaskManager.DelayNext(500);
		TaskManager.Enqueue(() => !GenericHelpers.TryGetAddonByName("SelectYesno", out addon), "Wait for SelectYesno to close");
		TaskManager.Enqueue(() => GenericHelpers.IsScreenReady());
	}

	private void AbortAutoGather(string? status = null)
	{
		if (Diadem.IsInside)
		{
			LeaveTheDiadem();
			return;
		}
		if (HasReducibleItems())
		{
			if (Player.Job != 18 || !GatherBuddy.Config.AutoGatherConfig.DeferReductionDuringFishingBuffs || (!IsFishing && !HasActiveFishingBuff()))
			{
				GatherBuddy.Log.Debug("[AutoGather] Found reducible items during abort, reducing before shutdown");
				if (Player.Job == 18)
				{
					if (IsGathering)
					{
						QueueQuitFishingTasks();
						return;
					}
					if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
					{
						TaskManager.Enqueue(delegate
						{
							AutoHook.SetPluginState?.Invoke(obj: false);
							AutoHook.SetAutoStartFishing?.Invoke(obj: false);
						});
					}
					ReduceItems(reduceAll: true, delegate
					{
						AbortAutoGather(status);
					});
				}
				else
				{
					ReduceItems(reduceAll: true, delegate
					{
						AbortAutoGather(status);
					});
				}
				return;
			}
			GatherBuddy.Log.Debug("[AutoGather] Skipping reduction during abort due to active fishing or buffs");
		}
		if (!string.IsNullOrEmpty(status))
		{
			AutoStatus = status;
		}
		if (GatherBuddy.Config.AutoGatherConfig.HonkMode)
		{
			Task.Run(delegate
			{
				_soundHelper.StartHonkSoundTask(3);
			});
		}
		CloseGatheringAddons();
		if (GatherBuddy.Config.AutoGatherConfig.GoHomeWhenDone)
		{
			EnqueueActionWithDelay(delegate
			{
				GoHome();
			});
		}
		TaskManager.Enqueue(delegate
		{
			Enabled = false;
			AutoStatus = status ?? AutoStatus;
		});
	}

	private unsafe void CloseGatheringAddons(bool closeGathering = true)
	{
		bool flag = MasterpieceAddon != null;
		bool flag2 = GatheringAddon != null;
		if (flag)
		{
			EnqueueActionWithDelay(delegate
			{
				AddonGatheringMasterpiece* masterpieceAddon = MasterpieceAddon;
				if (masterpieceAddon != null)
				{
					Callback.Fire(&((AddonGatheringMasterpiece)masterpieceAddon).AtkUnitBase, true, -1);
				}
			});
			TaskManager.Enqueue(() => MasterpieceAddon == null, "Wait until GatheringMasterpiece addon is closed");
			TaskManager.Enqueue(() => GatheringAddon != null, "Wait until Gathering addon pops up");
			TaskManager.DelayNext(300);
		}
		if (!closeGathering || !(flag2 || flag))
		{
			return;
		}
		TaskManager.Enqueue(delegate
		{
			AddonGathering* gatheringAddon = GatheringAddon;
			if (gatheringAddon != null && ((AddonGathering)gatheringAddon).IsReady)
			{
				Callback.Fire(&((AddonGathering)gatheringAddon).AtkUnitBase, true, -1);
				TaskManager.DelayNextImmediate(100);
				return false;
			}
			if (SelectYesnoAddon != null)
			{
				EnqueueActionWithDelay(delegate
				{
					AddonSelectYesno* selectYesnoAddon = SelectYesnoAddon;
					if (selectYesnoAddon != null)
					{
						new AddonMaster.SelectYesno(selectYesnoAddon).Yes();
					}
				}, immediate: true);
				TaskManager.EnqueueImmediate(() => !IsGathering, "Wait until Gathering addon is closed");
				return true;
			}
			return !IsGathering;
		}, "Wait until Gathering addon is closed or SelectYesno addon pops up");
	}

	private bool CheckCollectablesUnlocked(GatheringType gatheringType)
	{
		//IL_00c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cb: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cf: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00dd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ea: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ef: Unknown result type (might be due to invalid IL or missing references)
		//IL_0104: Unknown result type (might be due to invalid IL or missing references)
		//IL_010f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0114: Unknown result type (might be due to invalid IL or missing references)
		//IL_011f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0124: Unknown result type (might be due to invalid IL or missing references)
		//IL_0140: Unknown result type (might be due to invalid IL or missing references)
		//IL_0147: Expected O, but got Unknown
		//IL_0147: Unknown result type (might be due to invalid IL or missing references)
		//IL_014c: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b2: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b7: Unknown result type (might be due to invalid IL or missing references)
		if (gatheringType switch
		{
			GatheringType.Miner => DiscipleOfLand.MinerLevel, 
			GatheringType.Botanist => DiscipleOfLand.BotanistLevel, 
			GatheringType.Fisher => DiscipleOfLand.FisherLevel, 
			GatheringType.Multiple => Math.Max(DiscipleOfLand.MinerLevel, DiscipleOfLand.BotanistLevel), 
			_ => 0, 
		} < Actions.Collect.MinLevel)
		{
			Communicator.PrintError("You've put a collectable on the gathering list, but your level is not high enough to gather it.");
			return false;
		}
		uint num = gatheringType switch
		{
			GatheringType.Miner => Actions.Collect.QuestIds.Miner, 
			GatheringType.Botanist => Actions.Collect.QuestIds.Botanist, 
			_ => 0u, 
		};
		if (num != 0 && !QuestManager.IsQuestComplete(num))
		{
			Communicator.PrintError("You've put a collectable on the gathering list, but you haven't unlocked the collectables.");
			Quest row = Dalamud.GameData.GetExcelSheet<Quest>((ClientLanguage?)null, (string)null).GetRow(num);
			Level value = ((Quest)(ref row)).IssuerLocation.Value;
			Map value2 = ((Level)(ref value)).Map.Value;
			Vector2 vector = MapUtil.WorldToMap(new Vector2(((Level)(ref value)).X, ((Level)(ref value)).Z), value2);
			MapLinkPayload val = new MapLinkPayload(((Level)(ref value)).Territory.RowId, ((Level)(ref value)).Map.RowId, vector.X, vector.Y, 0.05f);
			SeStringBuilder val2 = new SeStringBuilder();
			val2.AddText("Collectables are unlocked by ").AddUiForeground((ushort)549).AddUiGlow((ushort)550)
				.AddQuestLink(num)
				.AddUiForeground((ushort)500)
				.AddUiGlow((ushort)501)
				.AddText($"{57531}")
				.AddUiGlowOff()
				.AddUiForegroundOff()
				.AddText(((object)((Quest)(ref row)).Name/*cast due to .constrained prefix*/).ToString())
				.Add((Payload)(object)RawPayload.LinkTerminator)
				.AddUiGlowOff()
				.AddUiForegroundOff()
				.AddText(" quest, which can be started in ")
				.AddUiForeground((ushort)549)
				.AddUiGlow((ushort)550)
				.Add((Payload)(object)val)
				.AddUiForeground((ushort)500)
				.AddUiGlow((ushort)501)
				.AddText($"{57531}")
				.AddUiGlowOff()
				.AddUiForegroundOff()
				.AddText(val.PlaceName + " " + val.CoordinateString)
				.Add((Payload)(object)RawPayload.LinkTerminator)
				.AddUiGlowOff()
				.AddUiForegroundOff()
				.AddText(".");
			Communicator.Print(val2.BuiltString);
			return false;
		}
		return true;
	}

	private bool ChangeGearSet(GatheringType job, int delay)
	{
		string text = job switch
		{
			GatheringType.Miner => GatherBuddy.Config.MinerSetName, 
			GatheringType.Botanist => GatherBuddy.Config.BotanistSetName, 
			GatheringType.Fisher => GatherBuddy.Config.FisherSetName, 
			_ => null, 
		};
		if (string.IsNullOrEmpty(text))
		{
			Communicator.PrintError($"No gear set for {job} configured.");
			return false;
		}
		bool isEnabled = job - 5 <= GatheringType.Quarrying;
		if (isEnabled && Player.Job == 18 && GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
		{
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(55, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[AutoGather] Swapping from FSH to ");
				builder.AppendFormatted(job);
				builder.AppendLiteral(", disabling AutoHook.");
			}
			logger.Debug(builder);
			try
			{
				AutoHook.SetPluginState(obj: false);
				AutoHook.SetAutoStartFishing?.Invoke(obj: false);
			}
			catch (Exception t)
			{
				log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(56, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("[AutoGather] Failed to disable AutoHook on gear change: ");
					builder2.AppendFormatted(t);
				}
				logger2.Error(builder2);
			}
			CleanupAutoHook();
		}
		_diademPathIndex = -1;
		Chat.ExecuteCommand("/gearset change \"" + text + "\"");
		TaskManager.DelayNext(Random.Shared.Next(delay, delay + 500));
		return true;
	}

	private void EnqueueEnsureAutoHookDisabled()
	{
		int attempt;
		if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
		{
			attempt = 0;
			TaskManager.Enqueue((Action)TryDisableOnce, "EnsureAutoHookDisabled");
		}
		void TryDisableOnce()
		{
			attempt++;
			bool flag = AutoHook.GetPluginState?.Invoke() ?? false;
			bool flag2 = AutoHook.GetAutoStartFishing?.Invoke() ?? false;
			bool isEnabled;
			if (!(flag || flag2))
			{
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(55, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[AutoGather] AutoHook fully disabled after ");
					builder.AppendFormatted(attempt);
					builder.AppendLiteral(" attempt(s).");
				}
				logger.Debug(builder);
			}
			else
			{
				Logger log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(91, 4, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("[AutoGather] AutoHook still enabled (plugin=");
					builder2.AppendFormatted(flag);
					builder2.AppendLiteral(", autoStart=");
					builder2.AppendFormatted(flag2);
					builder2.AppendLiteral("), ");
					builder2.AppendLiteral("attempt ");
					builder2.AppendFormatted(attempt);
					builder2.AppendLiteral("/");
					builder2.AppendFormatted(10);
					builder2.AppendLiteral(" – sending IPC disable.");
				}
				logger2.Debug(builder2);
				AutoHook.SetAutoStartFishing?.Invoke(obj: false);
				AutoHook.SetPluginState?.Invoke(obj: false);
				if (attempt >= 10)
				{
					GatherBuddy.Log.Warning("[AutoGather] Failed to fully disable AutoHook after max attempts.");
				}
				else
				{
					TaskManager.Enqueue((Action)TryDisableOnce, "EnsureAutoHookDisabled");
				}
			}
		}
	}

	internal void DebugClearVisited()
	{
		_activeItemList.DebugClearVisited();
	}

	internal void DebugMarkVisited(GatherTarget target)
	{
		_activeItemList.DebugMarkVisited(target);
	}

	private bool ValidateActiveItemsPerception()
	{
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0163: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c0: Unknown result type (might be due to invalid IL or missing references)
		bool isEnabled;
		bool isEnabled2;
		try
		{
			IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
			uint num = ((localPlayer != null) ? ((ICharacter)localPlayer).ClassJob.RowId : 0u);
			bool flag = num == 16;
			bool flag2 = num == 17;
			if (!flag && !flag2)
			{
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(103, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[AutoGather] Skipping perception validation on enable - player not on Miner or Botanist (current job: ");
					builder.AppendFormatted(num);
					builder.AppendLiteral(")");
				}
				logger.Debug(builder);
				isEnabled = true;
				return isEnabled;
			}
			int perception = DiscipleOfLand.Perception;
			List<(string, int)> list = new List<(string, int)>();
			if (!(_activeItemList.GetType().GetField("_listsManager", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(_activeItemList) is AutoGatherListsManager autoGatherListsManager))
			{
				isEnabled = true;
				return isEnabled;
			}
			foreach (var activeItem in autoGatherListsManager.ActiveItems)
			{
				if (!(activeItem.Item is Gatherable { GatheringData: var gatheringData } gatherable))
				{
					continue;
				}
				int perceptionReq = ((GatheringItem)(ref gatheringData)).PerceptionReq;
				if (perceptionReq == 0)
				{
					continue;
				}
				GatheringType gatheringType = gatherable.GatheringType.ToGroup();
				if ((!flag || gatheringType == GatheringType.Miner) && (!flag2 || gatheringType == GatheringType.Botanist))
				{
					Logger log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(58, 3, log, out isEnabled2);
					if (isEnabled2)
					{
						builder2.AppendLiteral("[AutoGather] Validating ");
						builder2.AppendFormatted(gatherable.Name[GatherBuddy.Language]);
						builder2.AppendLiteral(": requires ");
						builder2.AppendFormatted(perceptionReq);
						builder2.AppendLiteral(" perception (current: ");
						builder2.AppendFormatted(perception);
						builder2.AppendLiteral(")");
					}
					logger2.Debug(builder2);
					if (perception < perceptionReq)
					{
						list.Add((gatherable.Name[GatherBuddy.Language], perceptionReq));
					}
				}
			}
			if (list.Count > 0)
			{
				string value = string.Join(", ", list.Select<(string, int), string>(((string Name, int Required) x) => $"{x.Name} (needs {x.Required})"));
				Communicator.PrintError($"[AutoGather] Cannot enable AutoGather: Insufficient perception (current: {perception}): {value}");
				Logger log = GatherBuddy.Log;
				Logger logger3 = log;
				Logger.ErrorInterpolatedStringHandler builder3 = new Logger.ErrorInterpolatedStringHandler(61, 1, log, out isEnabled2);
				if (isEnabled2)
				{
					builder3.AppendLiteral("[AutoGather] AutoGather not enabled: Insufficient perception ");
					builder3.AppendFormatted(perception);
				}
				logger3.Error(builder3);
				isEnabled = false;
				return isEnabled;
			}
			isEnabled = true;
			return isEnabled;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger4 = log;
			Logger.ErrorInterpolatedStringHandler builder4 = new Logger.ErrorInterpolatedStringHandler(56, 2, log, out isEnabled2);
			if (isEnabled2)
			{
				builder4.AppendLiteral("[AutoGather] Error validating active items perception: ");
				builder4.AppendFormatted(ex.Message);
				builder4.AppendLiteral("\n");
				builder4.AppendFormatted(ex.StackTrace);
			}
			logger4.Error(builder4);
			isEnabled = true;
			return isEnabled;
		}
	}

	private bool ShouldWaitForAutoRetainer()
	{
		//IL_0410: Unknown result type (might be due to invalid IL or missing references)
		//IL_0415: Unknown result type (might be due to invalid IL or missing references)
		//IL_0419: Unknown result type (might be due to invalid IL or missing references)
		//IL_041e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0422: Unknown result type (might be due to invalid IL or missing references)
		//IL_0313: Unknown result type (might be due to invalid IL or missing references)
		//IL_0318: Unknown result type (might be due to invalid IL or missing references)
		//IL_031c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0321: Unknown result type (might be due to invalid IL or missing references)
		//IL_0325: Unknown result type (might be due to invalid IL or missing references)
		bool isEnabled;
		try
		{
			if (GatherBuddy.Config.AutoGatherConfig.AutoRetainerDelayForTimedNodes)
			{
				if (_currentGatherTarget.HasValue)
				{
					bool flag;
					switch (_currentGatherTarget.Value.Node?.NodeType)
					{
					case NodeType.Unspoiled:
					case NodeType.Legendary:
						flag = true;
						break;
					default:
						flag = false;
						break;
					}
					if (flag)
					{
						return false;
					}
				}
				GatherTarget nextOrDefault = _activeItemList.GetNextOrDefault();
				if (nextOrDefault != default(GatherTarget))
				{
					switch (nextOrDefault.Node?.NodeType)
					{
					case NodeType.Unspoiled:
					case NodeType.Legendary:
						isEnabled = true;
						break;
					default:
						isEnabled = false;
						break;
					}
					if (isEnabled && nextOrDefault.Time.InRange(AdjustedServerTime) && !_activeItemList.DebugVisitedTimedLocations.ContainsKey(nextOrDefault.Node))
					{
						return false;
					}
				}
			}
			if (AutoRetainer.GetEnabledRetainers == null || AutoRetainer.GetOfflineCharacterData == null)
			{
				return false;
			}
			Dictionary<ulong, HashSet<string>> dictionary = AutoRetainer.GetEnabledRetainers();
			if (dictionary == null || !dictionary.Any())
			{
				if (_autoRetainerMultiModeEnabled)
				{
					AutoRetainer.AbortAllTasks?.Invoke();
					AutoRetainer.DisableAllFunctions?.Invoke();
					_autoRetainerMultiModeEnabled = false;
				}
				return false;
			}
			int autoRetainerMultiModeThreshold = GatherBuddy.Config.AutoGatherConfig.AutoRetainerMultiModeThreshold;
			long num = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
			bool flag2 = false;
			long? num2 = null;
			foreach (var (arg, hashSet2) in dictionary)
			{
				if (!hashSet2.Any())
				{
					continue;
				}
				AutoRetainer.OfflineCharacterData offlineCharacterData = AutoRetainer.GetOfflineCharacterData(arg);
				if (offlineCharacterData == null || offlineCharacterData.RetainerData == null || !offlineCharacterData.Enabled)
				{
					continue;
				}
				foreach (AutoRetainer.OfflineRetainerData retainerDatum in offlineCharacterData.RetainerData)
				{
					if (!hashSet2.Contains(retainerDatum.Name) || !retainerDatum.HasVenture)
					{
						continue;
					}
					long num4 = retainerDatum.VentureEndsAt - num;
					if (num4 <= 0 || num4 <= autoRetainerMultiModeThreshold)
					{
						flag2 = true;
						long num5 = ((num4 <= 0) ? 0 : num4);
						if (!num2.HasValue || num5 < num2.Value)
						{
							num2 = num5;
						}
					}
				}
			}
			World value;
			if (flag2 && num2.HasValue)
			{
				if (!_autoRetainerMultiModeEnabled)
				{
					IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
					if (localPlayer != null)
					{
						DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(1, 2);
						defaultInterpolatedStringHandler.AppendFormatted<SeString>(((IGameObject)localPlayer).Name);
						defaultInterpolatedStringHandler.AppendLiteral("@");
						value = localPlayer.HomeWorld.Value;
						defaultInterpolatedStringHandler.AppendFormatted<ReadOnlySeString>(((World)(ref value)).Name);
						_originalCharacterNameWorld = defaultInterpolatedStringHandler.ToStringAndClear();
					}
					AutoRetainer.EnableMultiMode?.Invoke();
					_autoRetainerMultiModeEnabled = true;
				}
				AutoStatus = $"Waiting for retainers ({num2.Value}s remaining)...";
				return true;
			}
			if (_autoRetainerMultiModeEnabled)
			{
				AutoRetainer.AbortAllTasks?.Invoke();
				AutoRetainer.DisableAllFunctions?.Invoke();
				_autoRetainerMultiModeEnabled = false;
			}
			if (!string.IsNullOrEmpty(_originalCharacterNameWorld))
			{
				IPlayerCharacter localPlayer2 = Dalamud.Objects.LocalPlayer;
				if (localPlayer2 != null)
				{
					DefaultInterpolatedStringHandler defaultInterpolatedStringHandler2 = new DefaultInterpolatedStringHandler(1, 2);
					defaultInterpolatedStringHandler2.AppendFormatted<SeString>(((IGameObject)localPlayer2).Name);
					defaultInterpolatedStringHandler2.AppendLiteral("@");
					value = localPlayer2.HomeWorld.Value;
					defaultInterpolatedStringHandler2.AppendFormatted<ReadOnlySeString>(((World)(ref value)).Name);
					if (defaultInterpolatedStringHandler2.ToStringAndClear() != _originalCharacterNameWorld)
					{
						if (Lifestream.IsBusy != null && Lifestream.IsBusy())
						{
							AutoStatus = "Waiting for character change to complete...";
							return true;
						}
						if (Lifestream.Enabled && Lifestream.ChangeCharacter != null)
						{
							string[] array = _originalCharacterNameWorld.Split('@');
							if (array.Length == 2)
							{
								string text = array[0];
								string text2 = array[1];
								AutoStatus = $"Relogging to {text}@{text2}...";
								int num6 = Lifestream.ChangeCharacter(text, text2);
								if (num6 == 0)
								{
									return true;
								}
								Logger log = GatherBuddy.Log;
								Logger logger = log;
								Logger.WarningInterpolatedStringHandler builder = new Logger.WarningInterpolatedStringHandler(33, 2, log, out isEnabled);
								if (isEnabled)
								{
									builder.AppendLiteral("Failed to relog to ");
									builder.AppendFormatted(_originalCharacterNameWorld);
									builder.AppendLiteral(". Error code: ");
									builder.AppendFormatted(num6);
								}
								logger.Warning(builder);
								_originalCharacterNameWorld = null;
							}
							else
							{
								Logger log = GatherBuddy.Log;
								Logger logger2 = log;
								Logger.WarningInterpolatedStringHandler builder2 = new Logger.WarningInterpolatedStringHandler(26, 1, log, out isEnabled);
								if (isEnabled)
								{
									builder2.AppendLiteral("Invalid character format: ");
									builder2.AppendFormatted(_originalCharacterNameWorld);
								}
								logger2.Warning(builder2);
								_originalCharacterNameWorld = null;
							}
						}
						else
						{
							GatherBuddy.Log.Warning("Cannot relog - Lifestream not available");
							_originalCharacterNameWorld = null;
						}
					}
					else
					{
						if (!Player.Available || !Player.Interactable)
						{
							AutoStatus = "Waiting for player to be ready...";
							return true;
						}
						_originalCharacterNameWorld = null;
					}
				}
				return true;
			}
			return false;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger3 = log;
			Logger.ErrorInterpolatedStringHandler builder3 = new Logger.ErrorInterpolatedStringHandler(44, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder3.AppendLiteral("Failed to check AutoRetainer venture times: ");
				builder3.AppendFormatted(ex.Message);
			}
			logger3.Error(builder3);
			return false;
		}
	}

	public void Dispose()
	{
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Expected O, but got Unknown
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Expected O, but got Unknown
		_advancedUnstuck.Dispose();
		_activeItemList.Dispose();
		_diadem?.Dispose();
		Dalamud.Chat.CheckMessageHandled -= new OnCheckMessageHandledDelegate(OnMessageHandled);
		Dalamud.ToastGui.QuestToast -= new OnQuestToastDelegate(OnQuestToast);
	}

	private unsafe bool IsDiademAetherGaugeReady()
	{
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_003b: Unknown result type (might be due to invalid IL or missing references)
		AtkUnitBasePtr addonByName = Dalamud.GameGui.GetAddonByName("HWDAetherGauge", 1);
		if (addonByName == AtkUnitBasePtr.op_Implicit((IntPtr)IntPtr.Zero))
		{
			return false;
		}
		AtkUnitBase* ptr = (AtkUnitBase*)AtkUnitBasePtr.op_Implicit(addonByName);
		if (ptr == null || !((AtkUnitBase)ptr).IsVisible)
		{
			return false;
		}
		return *(int*)((nint)AtkUnitBasePtr.op_Implicit(addonByName) + 616) >= 200;
	}

	private IGameObject? FindNearbyEnemyForAether()
	{
		IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
		if (localPlayer == null)
		{
			return null;
		}
		Vector3 position = ((IGameObject)localPlayer).Position;
		IGameObject result = null;
		float num = 625f;
		foreach (IGameObject item in (IEnumerable<IGameObject>)Dalamud.Objects)
		{
			IBattleNpc val = (IBattleNpc)(object)((item is IBattleNpc) ? item : null);
			if (val != null && IsValidDiademEnemy(val))
			{
				float num2 = Vector3.DistanceSquared(position, ((IGameObject)val).Position);
				if (num2 < num)
				{
					num = num2;
					result = (IGameObject)(object)val;
				}
			}
		}
		return result;
	}

	private bool IsValidDiademEnemy(IBattleNpc bnpc)
	{
		if (((IGameObject)bnpc).IsDead)
		{
			return false;
		}
		if (!((IGameObject)bnpc).IsTargetable)
		{
			return false;
		}
		byte subKind = ((IGameObject)bnpc).SubKind;
		if ((subKind == 2 || subKind == 9) ? true : false)
		{
			return false;
		}
		return true;
	}

	private unsafe void TargetByGameObject(IGameObject gameObject)
	{
		TargetSystem* ptr = TargetSystem.Instance();
		if (ptr != null)
		{
			((TargetSystem)ptr).Target = (GameObject*)gameObject.Address;
		}
	}

	private unsafe bool TryUseAetherCannon()
	{
		if (!GatherBuddy.Config.AutoGatherConfig.DiademAutoAetherCannon)
		{
			return false;
		}
		if (!Diadem.IsInside)
		{
			return false;
		}
		if (Dalamud.Conditions[(ConditionFlag)4])
		{
			return false;
		}
		if (IsPathing)
		{
			return false;
		}
		if (DateTime.UtcNow - _lastAetherTarget < _aetherDebounce)
		{
			return false;
		}
		if (!IsDiademAetherGaugeReady())
		{
			return false;
		}
		IGameObject val = FindNearbyEnemyForAether();
		if (val == null)
		{
			return false;
		}
		ulong enemyId = val.GameObjectId;
		TargetByGameObject(val);
		_lastAetherTarget = DateTime.UtcNow;
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(36, 3, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("[Diadem] Targeting enemy ");
			builder.AppendFormatted<SeString>(val.Name);
			builder.AppendLiteral(" (ID: ");
			builder.AppendFormatted(enemyId);
			builder.AppendLiteral(") at ");
			builder.AppendFormatted(val.Position);
		}
		log.Debug(builder);
		TaskManager.DelayNext(100);
		TaskManager.Enqueue(delegate
		{
			IGameObject target = Dalamud.Targets.Target;
			bool isEnabled2;
			Logger log2;
			if (target == null || target.GameObjectId != enemyId)
			{
				log2 = GatherBuddy.Log;
				Logger logger = log2;
				Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(43, 1, log2, out isEnabled2);
				if (isEnabled2)
				{
					builder2.AppendLiteral("[Diadem] Target not set properly. Current: ");
					builder2.AppendFormatted<SeString>(((target != null) ? target.Name : null) ?? SeString.op_Implicit("null"));
				}
				logger.Debug(builder2);
				return true;
			}
			log2 = GatherBuddy.Log;
			Logger logger2 = log2;
			Logger.DebugInterpolatedStringHandler builder3 = new Logger.DebugInterpolatedStringHandler(40, 2, log2, out isEnabled2);
			if (isEnabled2)
			{
				builder3.AppendLiteral("[Diadem] Target confirmed: ");
				builder3.AppendFormatted<SeString>(target.Name);
				builder3.AppendLiteral(", distance: ");
				builder3.AppendFormatted(Vector3.Distance(Player.Position, target.Position), "F1");
				builder3.AppendLiteral("y");
			}
			logger2.Debug(builder3);
			return true;
		});
		EnqueueActionWithDelay(delegate
		{
			IGameObject target = Dalamud.Targets.Target;
			if (target == null)
			{
				GatherBuddy.Log.Debug("[Diadem] No target when trying to fire");
			}
			else
			{
				ActionManager* ptr = ActionManager.Instance();
				if (ptr == null)
				{
					GatherBuddy.Log.Debug("[Diadem] ActionManager.Instance() is null");
				}
				else
				{
					ulong gameObjectId = target.GameObjectId;
					uint actionStatus = ((ActionManager)ptr).GetActionStatus((ActionType)1, 19700u, 3758096384uL, true, true, (uint*)null);
					Logger log2 = GatherBuddy.Log;
					Logger logger = log2;
					bool isEnabled2;
					Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(46, 2, log2, out isEnabled2);
					if (isEnabled2)
					{
						builder2.AppendLiteral("[Diadem] Firing at target ID ");
						builder2.AppendFormatted(gameObjectId);
						builder2.AppendLiteral(", action status: ");
						builder2.AppendFormatted(actionStatus);
					}
					logger.Debug(builder2);
					if (actionStatus == 0)
					{
						bool t = ((ActionManager)ptr).UseAction((ActionType)1, 19700u, gameObjectId, 0u, (UseActionMode)0, 0u, (bool*)null);
						log2 = GatherBuddy.Log;
						Logger logger2 = log2;
						Logger.DebugInterpolatedStringHandler builder3 = new Logger.DebugInterpolatedStringHandler(29, 1, log2, out isEnabled2);
						if (isEnabled2)
						{
							builder3.AppendLiteral("[Diadem] UseAction returned: ");
							builder3.AppendFormatted(t);
						}
						logger2.Debug(builder3);
					}
					else
					{
						log2 = GatherBuddy.Log;
						Logger logger3 = log2;
						Logger.DebugInterpolatedStringHandler builder4 = new Logger.DebugInterpolatedStringHandler(41, 1, log2, out isEnabled2);
						if (isEnabled2)
						{
							builder4.AppendLiteral("[Diadem] Cannot use action, status code: ");
							builder4.AppendFormatted(actionStatus);
						}
						logger3.Debug(builder4);
					}
				}
			}
		});
		TaskManager.Enqueue(() => Dalamud.Conditions[(ConditionFlag)27], 1000, "Wait for aethercannon cast start");
		TaskManager.Enqueue(() => !Dalamud.Conditions[(ConditionFlag)27], 5000, "Wait for aethercannon cast finish");
		TaskManager.DelayNext(500);
		return true;
	}

	private bool HasActiveFishingBuff()
	{
		IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
		if (localPlayer == null)
		{
			return false;
		}
		return ((IEnumerable<IStatus>)((IBattleChara)localPlayer).StatusList).Any((IStatus status) => FishingBuffIds.Contains(status.StatusId));
	}

	private bool HasFoodBuff()
	{
		IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
		if (localPlayer == null)
		{
			return false;
		}
		return ((IEnumerable<IStatus>)((IBattleChara)localPlayer).StatusList).Any((IStatus status) => status.StatusId == 48);
	}

	private bool HasMedicineBuff()
	{
		IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
		if (localPlayer == null)
		{
			return false;
		}
		return ((IEnumerable<IStatus>)((IBattleChara)localPlayer).StatusList).Any((IStatus status) => status.StatusId == 49);
	}

	private bool TryUseFoodAndMedicine()
	{
		if (Player.Job != 18)
		{
			return false;
		}
		AutoGatherConfig config = GatherBuddy.Config.AutoGatherConfig;
		bool flag = config.UseFood && config.FoodItemId != 0 && !HasFoodBuff() && GetInventoryItemCount(config.FoodItemId) > 0;
		bool flag2 = config.UseMedicine && config.MedicineItemId != 0 && !HasMedicineBuff() && GetInventoryItemCount(config.MedicineItemId) > 0;
		if (!flag && !flag2)
		{
			return false;
		}
		if (HasActiveFishingBuff())
		{
			return false;
		}
		if (IsFishing || IsGathering)
		{
			GatherBuddy.Log.Debug("[Consumables] Quitting fishing to use food/medicine");
			QueueQuitFishingTasks();
			return true;
		}
		bool isEnabled;
		if (flag)
		{
			Logger log;
			if (GetInventoryItemCount(config.FoodItemId) > 0)
			{
				log = GatherBuddy.Log;
				Logger logger = log;
				Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(30, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[Consumables] Using food item ");
					builder.AppendFormatted(config.FoodItemId);
				}
				logger.Information(builder);
				EnqueueActionWithDelay(delegate
				{
					UseItem(config.FoodItemId);
				});
				return true;
			}
			log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.WarningInterpolatedStringHandler builder2 = new Logger.WarningInterpolatedStringHandler(58, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[Consumables] Configured food item ");
				builder2.AppendFormatted(config.FoodItemId);
				builder2.AppendLiteral(" not found in inventory");
			}
			logger2.Warning(builder2);
		}
		if (flag2)
		{
			Logger log = GatherBuddy.Log;
			Logger logger3 = log;
			Logger.InformationInterpolatedStringHandler builder3 = new Logger.InformationInterpolatedStringHandler(34, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder3.AppendLiteral("[Consumables] Using medicine item ");
				builder3.AppendFormatted(config.MedicineItemId);
			}
			logger3.Information(builder3);
			EnqueueActionWithDelay(delegate
			{
				UseItem(config.MedicineItemId);
			});
			return true;
		}
		return false;
	}

	private unsafe bool HandleFishingCollectable()
	{
		//IL_01b4: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_01fe: Unknown result type (might be due to invalid IL or missing references)
		//IL_0203: Unknown result type (might be due to invalid IL or missing references)
		//IL_02b7: Unknown result type (might be due to invalid IL or missing references)
		//IL_0253: Unknown result type (might be due to invalid IL or missing references)
		//IL_036e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0373: Unknown result type (might be due to invalid IL or missing references)
		//IL_0417: Unknown result type (might be due to invalid IL or missing references)
		//IL_041c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0441: Unknown result type (might be due to invalid IL or missing references)
		//IL_0446: Unknown result type (might be due to invalid IL or missing references)
		//IL_044f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0454: Unknown result type (might be due to invalid IL or missing references)
		//IL_03da: Unknown result type (might be due to invalid IL or missing references)
		//IL_05bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_0565: Unknown result type (might be due to invalid IL or missing references)
		//IL_04a7: Unknown result type (might be due to invalid IL or missing references)
		//IL_04c1: Unknown result type (might be due to invalid IL or missing references)
		//IL_04c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0613: Unknown result type (might be due to invalid IL or missing references)
		//IL_04e8: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_04f1: Unknown result type (might be due to invalid IL or missing references)
		//IL_04e1: Unknown result type (might be due to invalid IL or missing references)
		if (!GatherBuddy.Config.AutoGatherConfig.AutoCollectablesFishing)
		{
			return false;
		}
		AddonSelectYesno* selectYesnoAddon = SelectYesnoAddon;
		if (selectYesnoAddon == null || !((AddonSelectYesno)selectYesnoAddon).IsReady)
		{
			return false;
		}
		string textLegacy = new AddonMaster.SelectYesno(selectYesnoAddon).TextLegacy;
		if (!CollectablePatterns.Any(textLegacy.Contains))
		{
			return false;
		}
		Logger log = GatherBuddy.Log;
		Logger logger = log;
		bool isEnabled;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(57, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("[AutoCollectable] Detected collectable dialog with text: ");
			builder.AppendFormatted(textLegacy);
		}
		logger.Debug(builder);
		if (((AddonSelectYesno)selectYesnoAddon).AtkValuesCount < 15)
		{
			log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(62, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[AutoCollectable] Not enough AtkValues (");
				builder2.AppendFormatted(((AddonSelectYesno)selectYesnoAddon).AtkValuesCount);
				builder2.AppendLiteral("), cannot read item ID");
			}
			logger2.Debug(builder2);
			return false;
		}
		uint uInt = ((AtkValue)((byte*)((AddonSelectYesno)selectYesnoAddon).AtkValues + (nint)14 * (nint)Unsafe.SizeOf<AtkValue>())).UInt;
		if (uInt < 500000)
		{
			log = GatherBuddy.Log;
			Logger logger3 = log;
			Logger.DebugInterpolatedStringHandler builder3 = new Logger.DebugInterpolatedStringHandler(43, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder3.AppendLiteral("[AutoCollectable] Invalid encoded item ID: ");
				builder3.AppendFormatted(uInt);
			}
			logger3.Debug(builder3);
			return false;
		}
		uint num = uInt - 500000;
		log = GatherBuddy.Log;
		Logger logger4 = log;
		Logger.DebugInterpolatedStringHandler builder4 = new Logger.DebugInterpolatedStringHandler(59, 2, log, out isEnabled);
		if (isEnabled)
		{
			builder4.AppendLiteral("[AutoCollectable] Extracted item ID: ");
			builder4.AppendFormatted(num);
			builder4.AppendLiteral(" (from encoded value ");
			builder4.AppendFormatted(uInt);
			builder4.AppendLiteral(")");
		}
		logger4.Debug(builder4);
		Item? rowOrDefault = Dalamud.GameData.GetExcelSheet<Item>((ClientLanguage?)null, (string)null).GetRowOrDefault(num);
		if (rowOrDefault.HasValue)
		{
			Item value = rowOrDefault.Value;
			if (((Item)(ref value)).RowId != 0)
			{
				Item value2 = rowOrDefault.Value;
				if (!((Item)(ref value2)).IsCollectable)
				{
					log = GatherBuddy.Log;
					Logger logger5 = log;
					Logger.DebugInterpolatedStringHandler builder5 = new Logger.DebugInterpolatedStringHandler(47, 2, log, out isEnabled);
					if (isEnabled)
					{
						builder5.AppendLiteral("[AutoCollectable] Item [");
						builder5.AppendFormatted(((Item)(ref value2)).RowId);
						builder5.AppendLiteral("] ");
						builder5.AppendFormatted<ReadOnlySeString>(((Item)(ref value2)).Name);
						builder5.AppendLiteral(" is not a collectable");
					}
					logger5.Debug(builder5);
					return false;
				}
				log = GatherBuddy.Log;
				Logger logger6 = log;
				Logger.DebugInterpolatedStringHandler builder6 = new Logger.DebugInterpolatedStringHandler(35, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder6.AppendLiteral("[AutoCollectable] Detected item [");
					builder6.AppendFormatted(((Item)(ref value2)).RowId);
					builder6.AppendLiteral("] ");
					builder6.AppendFormatted<ReadOnlySeString>(((Item)(ref value2)).Name);
				}
				logger6.Debug(builder6);
				if (!int.TryParse(Regex.Match(textLegacy, "\\d+").Value, out var result))
				{
					GatherBuddy.Log.Debug("[AutoCollectable] Failed to parse collectability value from text");
					return false;
				}
				log = GatherBuddy.Log;
				Logger logger7 = log;
				Logger.DebugInterpolatedStringHandler builder7 = new Logger.DebugInterpolatedStringHandler(49, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder7.AppendLiteral("[AutoCollectable] Detected collectability value: ");
					builder7.AppendFormatted(result);
				}
				logger7.Debug(builder7);
				log = GatherBuddy.Log;
				Logger logger8 = log;
				Logger.DebugInterpolatedStringHandler builder8 = new Logger.DebugInterpolatedStringHandler(71, 2, log, out isEnabled);
				RowRef additionalData;
				if (isEnabled)
				{
					builder8.AppendLiteral("[AutoCollectable] Item data - AetherialReduce: ");
					builder8.AppendFormatted(((Item)(ref value2)).AetherialReduce);
					builder8.AppendLiteral(", AdditionalData.RowId: ");
					additionalData = ((Item)(ref value2)).AdditionalData;
					builder8.AppendFormatted(((RowRef)(ref additionalData)).RowId);
				}
				logger8.Debug(builder8);
				if (((Item)(ref value2)).AetherialReduce > 0)
				{
					log = GatherBuddy.Log;
					Logger logger9 = log;
					Logger.DebugInterpolatedStringHandler builder9 = new Logger.DebugInterpolatedStringHandler(49, 2, log, out isEnabled);
					if (isEnabled)
					{
						builder9.AppendLiteral("[AutoCollectable] Accepting [");
						builder9.AppendFormatted(((Item)(ref value2)).RowId);
						builder9.AppendLiteral("] ");
						builder9.AppendFormatted<ReadOnlySeString>(((Item)(ref value2)).Name);
						builder9.AppendLiteral(" - aethersand fish");
					}
					logger9.Debug(builder9);
					Callback.Fire(&((AddonSelectYesno)selectYesnoAddon).AtkUnitBase, true, 0);
					return true;
				}
				additionalData = ((Item)(ref value2)).AdditionalData;
				if (((RowRef)(ref additionalData)).RowId != 0)
				{
					ExcelSheet<WKSItemInfo> excelSheet = Dalamud.GameData.GetExcelSheet<WKSItemInfo>((ClientLanguage?)null, (string)null);
					additionalData = ((Item)(ref value2)).AdditionalData;
					WKSItemInfo row = excelSheet.GetRow(((RowRef)(ref additionalData)).RowId);
					if (((WKSItemInfo)(ref row)).RowId != 0)
					{
						log = GatherBuddy.Log;
						Logger logger10 = log;
						Logger.DebugInterpolatedStringHandler builder10 = new Logger.DebugInterpolatedStringHandler(51, 3, log, out isEnabled);
						if (isEnabled)
						{
							builder10.AppendLiteral("[AutoCollectable] Accepting [");
							builder10.AppendFormatted(((Item)(ref value2)).RowId);
							builder10.AppendLiteral("] ");
							builder10.AppendFormatted<ReadOnlySeString>(((Item)(ref value2)).Name);
							builder10.AppendLiteral(" - stellar fish for ");
							WKSItemSubCategory? valueNullable = ((WKSItemInfo)(ref row)).WKSItemSubCategory.ValueNullable;
							ReadOnlySeString t;
							if (!valueNullable.HasValue)
							{
								t = ReadOnlySeString.op_Implicit("null");
							}
							else
							{
								WKSItemSubCategory valueOrDefault = valueNullable.GetValueOrDefault();
								t = ((WKSItemSubCategory)(ref valueOrDefault)).Name;
							}
							builder10.AppendFormatted<ReadOnlySeString>(t);
						}
						logger10.Debug(builder10);
						Callback.Fire(&((AddonSelectYesno)selectYesnoAddon).AtkUnitBase, true, 0);
						return true;
					}
					log = GatherBuddy.Log;
					Logger logger11 = log;
					Logger.DebugInterpolatedStringHandler builder11 = new Logger.DebugInterpolatedStringHandler(55, 2, log, out isEnabled);
					if (isEnabled)
					{
						builder11.AppendLiteral("[AutoCollectable] No CollectablesShopItem found for [");
						builder11.AppendFormatted(((Item)(ref value2)).RowId);
						builder11.AppendLiteral("] ");
						builder11.AppendFormatted<ReadOnlySeString>(((Item)(ref value2)).Name);
					}
					logger11.Debug(builder11);
				}
				else
				{
					log = GatherBuddy.Log;
					Logger logger12 = log;
					Logger.DebugInterpolatedStringHandler builder12 = new Logger.DebugInterpolatedStringHandler(55, 2, log, out isEnabled);
					if (isEnabled)
					{
						builder12.AppendLiteral("[AutoCollectable] No CollectablesShopItem found for [");
						builder12.AppendFormatted(((Item)(ref value2)).RowId);
						builder12.AppendLiteral("] ");
						builder12.AppendFormatted<ReadOnlySeString>(((Item)(ref value2)).Name);
					}
					logger12.Debug(builder12);
				}
				log = GatherBuddy.Log;
				Logger logger13 = log;
				Logger.DebugInterpolatedStringHandler builder13 = new Logger.DebugInterpolatedStringHandler(70, 3, log, out isEnabled);
				if (isEnabled)
				{
					builder13.AppendLiteral("[AutoCollectable] Accepting [");
					builder13.AppendFormatted(((Item)(ref value2)).RowId);
					builder13.AppendLiteral("] ");
					builder13.AppendFormatted<ReadOnlySeString>(((Item)(ref value2)).Name);
					builder13.AppendLiteral(" - generic collectable fish with value ");
					builder13.AppendFormatted(result);
				}
				logger13.Debug(builder13);
				Callback.Fire(&((AddonSelectYesno)selectYesnoAddon).AtkUnitBase, true, 0);
				return true;
			}
		}
		log = GatherBuddy.Log;
		Logger logger14 = log;
		Logger.DebugInterpolatedStringHandler builder14 = new Logger.DebugInterpolatedStringHandler(46, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder14.AppendLiteral("[AutoCollectable] Failed to find item with ID ");
			builder14.AppendFormatted(num);
		}
		logger14.Debug(builder14);
		return false;
	}

	private unsafe void EnqueueNodeInteraction(IGameObject gameObject, Gatherable targetItem)
	{
		//IL_002b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Expected O, but got Unknown
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Expected O, but got Unknown
		TargetSystem* targetSystem = TargetSystem.Instance();
		Dalamud.ToastGui.ErrorToast -= new OnErrorToastDelegate(HandleNodeInteractionErrorToast);
		Dalamud.ToastGui.ErrorToast += new OnErrorToastDelegate(HandleNodeInteractionErrorToast);
		if (targetSystem == null)
		{
			return;
		}
		TaskManager.Enqueue(delegate
		{
			_lastNodeInteractionTime = Environment.TickCount64;
			((TargetSystem)targetSystem).OpenObjectInteraction((GameObject*)gameObject.Address);
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(63, 3, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Interacting with node, ");
				builder.AppendLiteral("distanceXZ: ");
				builder.AppendFormatted(Vector2.Distance(gameObject.Position.ToVector2(), Player.Position.ToVector2()));
				builder.AppendLiteral(", ");
				builder.AppendLiteral("distanceY: ");
				builder.AppendFormatted(Player.Position.Y - gameObject.Position.Y);
				builder.AppendLiteral(", ");
				builder.AppendLiteral("Conditions: ");
				builder.AppendFormatted(string.Join(' ', Dalamud.Conditions.AsReadOnlySet()));
				builder.AppendLiteral(".");
			}
			log.Debug(builder);
		});
		TaskManager.Enqueue(delegate
		{
			if (Dalamud.Conditions[(ConditionFlag)6])
			{
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(22, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Opening node took ");
					builder.AppendFormatted(Environment.TickCount64 - _lastNodeInteractionTime);
					builder.AppendLiteral(" ms.");
				}
				log.Debug(builder);
				return true;
			}
			return false;
		}, 1100, "Node interaction");
		TaskManager.Enqueue(delegate
		{
			//IL_0011: Unknown result type (might be due to invalid IL or missing references)
			//IL_001b: Expected O, but got Unknown
			Dalamud.ToastGui.ErrorToast -= new OnErrorToastDelegate(HandleNodeInteractionErrorToast);
			if (!Dalamud.Conditions[(ConditionFlag)6] && Dalamud.Conditions[(ConditionFlag)4] && Dalamud.Conditions[(ConditionFlag)77] && !Dalamud.Conditions[(ConditionFlag)81])
			{
				ForceLandAndDismount();
			}
		});
	}

	private void HandleNodeInteractionErrorToast(ref SeString message, ref bool isHandled)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Expected O, but got Unknown
		Dalamud.ToastGui.ErrorToast -= new OnErrorToastDelegate(HandleNodeInteractionErrorToast);
		string textValue = message.TextValue;
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(40, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("Node interaction error toast detected: ");
			builder.AppendFormatted(textValue);
			builder.AppendLiteral(".");
		}
		log.Debug(builder);
		TaskManager.Abort();
		if (Dalamud.Conditions[(ConditionFlag)77])
		{
			ForceLandAndDismount();
		}
		else
		{
			TaskManager.DelayNext(400);
		}
	}

	private unsafe void EnqueueSpearfishingNodeInteraction(IGameObject gameObject, global::GatherBuddy.Classes.Fish targetFish)
	{
		//IL_011b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0120: Unknown result type (might be due to invalid IL or missing references)
		TargetSystem* targetSystem = TargetSystem.Instance();
		if (targetSystem == null)
		{
			return;
		}
		if (targetFish != null)
		{
			global::GatherBuddy.Classes.Fish fish = targetFish;
			bool flag = false;
			if (targetFish.Predators.Any())
			{
				List<global::GatherBuddy.Classes.Fish> fishToTrack = targetFish.Predators.Select(((global::GatherBuddy.Classes.Fish, int) p) => p.Item1).ToList();
				SnapshotSpearfishingInventory(fishToTrack);
				var (fish2, num) = targetFish.Predators.First();
				if ((SpearfishingSessionCatches.TryGetValue(fish2.ItemId, out var value) ? value : 0) < num)
				{
					fish = fish2;
					flag = true;
				}
			}
			if (flag)
			{
				if (Player.Status.Any((IStatus s) => ((ReadOnlySpan<uint>)Actions.CollectorsGlove.StatusProvide).Contains(s.StatusId)))
				{
					TaskManager.Enqueue(delegate
					{
						UseAction(Actions.CollectorsGlove);
					});
					TaskManager.DelayNext(1000);
				}
			}
			else
			{
				Item itemData = fish.ItemData;
				if (((Item)(ref itemData)).IsCollectable && Player.Status.All((IStatus s) => !((ReadOnlySpan<uint>)Actions.CollectorsGlove.StatusProvide).Contains(s.StatusId)))
				{
					TaskManager.Enqueue(delegate
					{
						UseAction(Actions.CollectorsGlove);
					});
					TaskManager.DelayNext(1000);
				}
			}
		}
		TaskManager.Enqueue(delegate
		{
			((TargetSystem)targetSystem).OpenObjectInteraction((GameObject*)gameObject.Address);
		});
		TaskManager.Enqueue(() => Dalamud.Conditions[(ConditionFlag)6], 500);
		TaskManager.Enqueue(delegate
		{
			if (!Dalamud.Conditions[(ConditionFlag)6])
			{
				((TargetSystem)targetSystem).OpenObjectInteraction((GameObject*)gameObject.Address);
			}
		});
		TaskManager.Enqueue(() => Dalamud.Conditions[(ConditionFlag)6], 500);
	}

	private void EnqueueGatherItem(ItemSlot slot)
	{
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		Item itemData = slot.Item.ItemData;
		if (((Item)(ref itemData)).IsCollectable)
		{
			CurrentCollectableRotation = new CollectableRotation(MatchConfigPreset(slot.Item), slot.Item, _activeItemList.FirstOrDefault((GatherTarget x) => x.Item == slot.Item).Quantity);
		}
		EnqueueActionWithDelay(slot.Gather);
		if (slot.Item.IsTreasureMap)
		{
			TaskManager.Enqueue(() => Dalamud.Conditions[(ConditionFlag)42], 1000);
			TaskManager.Enqueue(() => !Dalamud.Conditions[(ConditionFlag)42]);
			TaskManager.Enqueue((Action)DiscipleOfLand.RefreshNextTreasureMapAllowance, (string?)null);
		}
	}

	private (bool UseSkills, ItemSlot Slot) GetItemSlotToGather(GatherTarget gatherTarget)
	{
		if (GatheringWindowReader == null)
		{
			throw new InvalidOperationException("GatheringWindowReader is null");
		}
		List<ItemSlot> list = GatheringWindowReader.ItemSlots.Where((ItemSlot i) => !i.IsEmpty).Where(CheckItemOvercap).ToList();
		if (GatherBuddy.Config.AutoGatherConfig.AlwaysGatherMaps && list.Any((ItemSlot i) => i.Item.IsTreasureMap) && DiscipleOfLand.NextTreasureMapAllowance < GatherBuddy.Time.ServerTime.DateTime)
		{
			return (UseSkills: false, Slot: list.First((ItemSlot i) => i.Item.IsTreasureMap));
		}
		ItemSlot itemSlot = ((gatherTarget != default(GatherTarget)) ? list.FirstOrDefault((ItemSlot a) => gatherTarget.Gatherable?.ItemId == a.Item.ItemId) : null);
		if (HasGivingLandBuff && (itemSlot == null || !itemSlot.Item.IsCrystal))
		{
			ItemSlot anyCrystalInNode = GetAnyCrystalInNode();
			if (anyCrystalInNode != null)
			{
				return (UseSkills: true, Slot: anyCrystalInNode);
			}
		}
		if (itemSlot != null && itemSlot.Item.GetTotalCount() < gatherTarget.Quantity)
		{
			return (UseSkills: !itemSlot.IsCollectable, Slot: itemSlot);
		}
		IEnumerable<ItemSlot> source = from i in ItemsToGather
			join s in list on i.Item equals s.Item
			select s;
		IEnumerable<ItemSlot> source2 = from i in _plugin.AutoGatherListsManager.FallbackItems
			join s in list on i.Item equals s.Item
			select (Slot: s, Quantity: i.Quantity) into x
			where CheckItemOvercap(x.Slot)
			where x.Slot.Item.GetTotalCount() < x.Quantity
			select x.Slot;
		bool useSkillsForFallbackItems = GatherBuddy.Config.AutoGatherConfig.UseSkillsForFallbackItems;
		ItemSlot itemSlot2 = source.FirstOrDefault();
		if (itemSlot2 != null)
		{
			return (UseSkills: !itemSlot2.IsCollectable, Slot: itemSlot2);
		}
		itemSlot2 = source2.FirstOrDefault();
		if (itemSlot2 != null)
		{
			return (UseSkills: useSkillsForFallbackItems && !itemSlot2.IsCollectable, Slot: itemSlot2);
		}
		if (Diadem.IsInside && gatherTarget != default(GatherTarget) && gatherTarget.Gatherable != null)
		{
			int targetLevel = gatherTarget.Gatherable.Level;
			itemSlot2 = (from s in list
				where s.Item != null && s.Item.Level == targetLevel
				where !s.Item.IsTreasureMap && !s.IsCollectable
				orderby s.ItemLevel descending
				select s).FirstOrDefault();
			if (itemSlot2 != null)
			{
				return (UseSkills: false, Slot: itemSlot2);
			}
		}
		if (GatherBuddy.Config.AutoGatherConfig.AbandonNodes)
		{
			throw new NoGatherableItemsInNodeException();
		}
		if (itemSlot != null)
		{
			return (UseSkills: false, Slot: itemSlot);
		}
		itemSlot2 = GetAnyCrystalInNode();
		if (itemSlot2 != null)
		{
			return (UseSkills: false, Slot: itemSlot2);
		}
		itemSlot2 = list.FirstOrDefault(delegate(ItemSlot s)
		{
			Gatherable item = s.Item;
			return item != null && !item.IsTreasureMap && !s.IsCollectable;
		});
		if (itemSlot2 != null)
		{
			return (UseSkills: false, Slot: itemSlot2);
		}
		throw new NoGatherableItemsInNodeException();
	}

	private bool CheckItemOvercap(ItemSlot s)
	{
		if (s.Item == null)
		{
			return false;
		}
		if (s.Item.IsTreasureMap && GetInventoryItemCount(s.Item.ItemId) != 0)
		{
			return false;
		}
		if (s.Item.IsCrystal && GetInventoryItemCount(s.Item.ItemId) > 9999 - s.Yield)
		{
			return false;
		}
		return true;
	}

	private ItemSlot? GetAnyCrystalInNode()
	{
		if (GatheringWindowReader == null)
		{
			throw new InvalidOperationException("GatheringWindowReader is null");
		}
		return (from s in (from s in GatheringWindowReader.ItemSlots
				where !s.IsEmpty
				where s.Item.IsCrystal
				select s).Where(CheckItemOvercap)
			join i in from i in _activeItemList
				where i.Gatherable?.IsCrystal ?? false
				select i on s.Item equals i.Item into x
			select (Slot: s, Order: x.Any() ? 1 : 0) into x
			orderby x.Order, x.Slot.Item.GetInventoryCount()
			select x.Slot).FirstOrDefault();
	}

	private unsafe void EnqueueDismount()
	{
		TaskManager.Enqueue((Action)StopNavigation, (string?)null);
		ActionManager* am = ActionManager.Instance();
		TaskManager.Enqueue(delegate
		{
			if (Dalamud.Conditions[(ConditionFlag)4])
			{
				((ActionManager)am).UseAction((ActionType)13, 0u, 3758096384uL, 0u, (UseActionMode)0, 0u, (bool*)null);
			}
		}, "Dismount");
		TaskManager.Enqueue(() => !Dalamud.Conditions[(ConditionFlag)77] && CanAct, 1000, "Wait for not in flight");
		TaskManager.Enqueue(delegate
		{
			if (Dalamud.Conditions[(ConditionFlag)4])
			{
				((ActionManager)am).UseAction((ActionType)13, 0u, 3758096384uL, 0u, (UseActionMode)0, 0u, (bool*)null);
			}
		}, "Dismount 2");
		TaskManager.Enqueue(() => !Dalamud.Conditions[(ConditionFlag)4] && CanAct, 1000, "Wait for dismount");
		TaskManager.Enqueue(delegate
		{
			if (!Dalamud.Conditions[(ConditionFlag)4])
			{
				TaskManager.DelayNextImmediate(500);
			}
		});
	}

	private unsafe void EnqueueMountUp()
	{
		ActionManager* am = ActionManager.Instance();
		uint mount = GatherBuddy.Config.AutoGatherConfig.AutoGatherMountId;
		Action action;
		if (IsMountUnlocked(mount) && ((ActionManager)am).GetActionStatus((ActionType)13, mount, 3758096384uL, true, true, (uint*)null) == 0)
		{
			action = delegate
			{
				((ActionManager)am).UseAction((ActionType)13, mount, 3758096384uL, 0u, (UseActionMode)0, 0u, (bool*)null);
			};
		}
		else
		{
			if (((ActionManager)am).GetActionStatus((ActionType)5, 24u, 3758096384uL, true, true, (uint*)null) != 0)
			{
				return;
			}
			action = delegate
			{
				((ActionManager)am).UseAction((ActionType)5, 24u, 3758096384uL, 0u, (UseActionMode)0, 0u, (bool*)null);
			};
		}
		EnqueueActionWithDelay(action);
		TaskManager.Enqueue(() => Dalamud.Conditions[(ConditionFlag)4], 2000);
	}

	private unsafe bool CanMount()
	{
		return ((ActionManager)ActionManager.Instance()).GetActionStatus((ActionType)13, 0u, 3758096384uL, true, true, (uint*)null) == 0;
	}

	private unsafe bool IsMountUnlocked(uint mount)
	{
		PlayerState* ptr = PlayerState.Instance();
		if (ptr == null)
		{
			return false;
		}
		return ((PlayerState)ptr).IsMountUnlocked(mount);
	}

	private void MoveToCloseNode(IGameObject gameObject, Gatherable targetItem, ConfigPreset config)
	{
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_0077: Unknown result type (might be due to invalid IL or missing references)
		//IL_007c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0139: Unknown result type (might be due to invalid IL or missing references)
		//IL_013e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0162: Unknown result type (might be due to invalid IL or missing references)
		//IL_0167: Unknown result type (might be due to invalid IL or missing references)
		if (!Player.Available)
		{
			return;
		}
		float num = Vector2.Distance(gameObject.Position.ToVector2(), Player.Position.ToVector2());
		float num2 = Math.Abs(gameObject.Position.Y - Player.Position.Y);
		if ((double)num < 3.5)
		{
			Item itemData = targetItem.ItemData;
			bool flag = ((Item)(ref itemData)).IsCollectable && ((ICharacter)Player.Object).CurrentGp < config.CollectableMinGP;
			bool num3 = flag;
			itemData = targetItem.ItemData;
			flag = num3 | (!((Item)(ref itemData)).IsCollectable && ((ICharacter)Player.Object).CurrentGp < config.GatherableMinGP);
			if (Dalamud.Conditions[(ConditionFlag)4] && (flag || GetConsumablesWithCastTime(config) != 0))
			{
				EnqueueDismount();
				TaskManager.Enqueue(delegate
				{
					if (Dalamud.Conditions[(ConditionFlag)4] && Dalamud.Conditions[(ConditionFlag)77] && !Dalamud.Conditions[(ConditionFlag)81])
					{
						ForceLandAndDismount();
					}
				});
				return;
			}
			if (flag)
			{
				StopNavigation();
				AutoStatus = "Waiting for GP to regenerate...";
				return;
			}
			uint consumable = GetConsumablesWithCastTime(config);
			if (consumable != 0)
			{
				if (IsPathing)
				{
					StopNavigation();
					return;
				}
				EnqueueActionWithDelay(delegate
				{
					UseItem(consumable);
				});
				return;
			}
			int perception = DiscipleOfLand.Perception;
			GatheringItem gatheringData = targetItem.GatheringData;
			if (perception < ((GatheringItem)(ref gatheringData)).PerceptionReq)
			{
				DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(66, 2);
				defaultInterpolatedStringHandler.AppendLiteral("Insufficient Perception to gather this item. Required: ");
				gatheringData = targetItem.GatheringData;
				defaultInterpolatedStringHandler.AppendFormatted(((GatheringItem)(ref gatheringData)).PerceptionReq);
				defaultInterpolatedStringHandler.AppendLiteral(", current: ");
				defaultInterpolatedStringHandler.AppendFormatted(DiscipleOfLand.Perception);
				Communicator.PrintError(defaultInterpolatedStringHandler.ToStringAndClear());
				AbortAutoGather();
			}
			else if (num2 < 3f && (!_navState.offset || !Dalamud.Conditions[(ConditionFlag)77] || !IsPathing))
			{
				StopNavigation();
				EnqueueNodeInteraction(gameObject, targetItem);
			}
			else
			{
				Navigate(gameObject.Position, shouldFly: false, direct: false, gameObject.BaseId);
			}
		}
		else
		{
			Navigate(gameObject.Position, ShouldFly(gameObject.Position), direct: false, gameObject.BaseId);
		}
	}

	private void ForceLandAndDismount()
	{
		Vector3? vector = VNavmesh.Query.Mesh.NearestPoint(Player.Position, 5f, 5f);
		if (vector.HasValue)
		{
			Navigate(vector.Value, shouldFly: true, direct: true);
			TaskManager.Enqueue(() => !IsPathGenerating);
			TaskManager.DelayNext(50);
			TaskManager.Enqueue(() => !IsPathing, 1000);
			EnqueueDismount();
		}
		TaskManager.Enqueue(delegate
		{
			if (Dalamud.Conditions[(ConditionFlag)4])
			{
				_advancedUnstuck.Force();
			}
		});
	}

	private void MoveToCloseSpearfishingNode(IGameObject gameObject, global::GatherBuddy.Classes.Fish targetFish)
	{
		float num = Vector2.Distance(gameObject.Position.ToVector2(), Player.Position.ToVector2());
		float num2 = Math.Abs(gameObject.Position.Y - Player.Position.Y);
		if ((double)num < 3.5)
		{
			if (num2 < 3f)
			{
				if (Dalamud.Conditions[(ConditionFlag)4])
				{
					EnqueueDismount();
				}
				else
				{
					EnqueueSpearfishingNodeInteraction(gameObject, targetFish);
				}
			}
			if (Dalamud.Conditions[(ConditionFlag)81])
			{
				return;
			}
			TaskManager.Enqueue(delegate
			{
				if (!Dalamud.Conditions[(ConditionFlag)6])
				{
					Navigate(gameObject.Position, shouldFly: false, direct: false, gameObject.BaseId);
				}
			});
		}
		else if (num < Math.Max(GatherBuddy.Config.AutoGatherConfig.MountUpDistance, 5f))
		{
			Navigate(gameObject.Position, shouldFly: false, direct: false, gameObject.BaseId);
		}
		else
		{
			Navigate(gameObject.Position, ShouldFly(gameObject.Position), direct: false, gameObject.BaseId);
		}
	}

	private void StopNavigation()
	{
		StopPathfinding();
		_navState = default((Task<List<Vector3>>, CancellationTokenSource, Vector3, bool, bool, bool, bool, PathfindingStage, long, int));
		if (VNavmesh.Enabled)
		{
			VNavmesh.Path.Stop();
		}
	}

	private void StopPathfinding()
	{
		if (_navState.cts != null && _navState.task != null)
		{
			CancellationTokenSource cts = _navState.cts;
			cts.Cancel();
			_navState.task.ContinueWith(delegate
			{
				cts.Dispose();
			});
			_navState.task = null;
			_navState.cts = null;
		}
	}

	private unsafe void SetRotation(Angle angle)
	{
		if (Player.Available)
		{
			GameObject* address = (GameObject*)((IGameObject)Player.Object).Address;
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(20, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Setting rotation to ");
				builder.AppendFormatted(angle.Rad);
			}
			log.Debug(builder);
			((GameObject)address).SetRotation(angle.Rad);
		}
	}

	private void Navigate(Vector3 destination, bool shouldFly, bool direct = false, uint? nodeId = null)
	{
		bool flag = Vector2.Distance(destination.ToVector2(), Player.Position.ToVector2()) >= GatherBuddy.Config.AutoGatherConfig.MountUpDistance && CanMount();
		if (!Dalamud.Conditions[(ConditionFlag)4] && flag)
		{
			EnqueueMountUp();
			if (!GatherBuddy.Config.AutoGatherConfig.MoveWhileMounting)
			{
				StopNavigation();
				return;
			}
		}
		float landingDistance = GatherBuddy.Config.AutoGatherConfig.LandingDistance;
		bool isEnabled;
		if (_navState.destination == destination && _navState.stage == PathfindingStage.RetryCombinedPathfinding && _navState.task == null && Environment.TickCount64 - _navState.lastTry > 1000)
		{
			_navState.lastTry = Environment.TickCount64;
			_navState.cts = new CancellationTokenSource();
			_navState.task = FindCombinedPath(Player.Position, destination, landingDistance, Dalamud.Conditions[(ConditionFlag)77], _navState.cts.Token);
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(34, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Retrying combined pathfinding to ");
				builder.AppendFormatted(destination);
				builder.AppendLiteral(".");
			}
			logger.Debug(builder);
		}
		else
		{
			if (_navState.destination == destination && (IsPathing || _navState.task != null))
			{
				return;
			}
			StopPathfinding();
			shouldFly &= flag || Dalamud.Conditions[(ConditionFlag)4];
			shouldFly |= Dalamud.Conditions[(ConditionFlag)81];
			Vector3 correctedDestination = GetCorrectedDestination(in destination, Player.Position, nodeId);
			_navState = default((Task<List<Vector3>>, CancellationTokenSource, Vector3, bool, bool, bool, bool, PathfindingStage, long, int));
			_navState.destination = destination;
			_navState.flying = shouldFly;
			_navState.mountingUp = shouldFly && !Dalamud.Conditions[(ConditionFlag)4] && !Dalamud.Conditions[(ConditionFlag)81];
			_navState.direct = direct || !shouldFly || landingDistance == 0f || destination != correctedDestination || Dalamud.Conditions[(ConditionFlag)81];
			_navState.offset = destination != correctedDestination;
			_navState.cts = new CancellationTokenSource();
			if (_navState.direct)
			{
				_navState.task = VNavmesh.Nav.PathfindCancelable(Player.Position, correctedDestination, shouldFly, _navState.cts.Token);
				Logger log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(55, 3, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("Starting direct pathfinding to ");
					builder2.AppendFormatted(correctedDestination);
					builder2.AppendLiteral(" (original: ");
					builder2.AppendFormatted(destination);
					builder2.AppendLiteral("), flying: ");
					builder2.AppendFormatted(shouldFly);
					builder2.AppendLiteral(".");
				}
				logger2.Debug(builder2);
			}
			else
			{
				_navState.lastTry = Environment.TickCount64;
				_navState.stage = PathfindingStage.InitialCombinedPathfinding;
				_navState.task = FindCombinedPath(Player.Position, destination, landingDistance, Dalamud.Conditions[(ConditionFlag)77], _navState.cts.Token);
				Logger log = GatherBuddy.Log;
				Logger logger3 = log;
				Logger.DebugInterpolatedStringHandler builder3 = new Logger.DebugInterpolatedStringHandler(34, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder3.AppendLiteral("Starting combined pathfinding to ");
					builder3.AppendFormatted(destination);
					builder3.AppendLiteral(".");
				}
				logger3.Debug(builder3);
			}
		}
	}

	private void HandlePathfinding()
	{
		if (_navState.destination == default(Vector3))
		{
			return;
		}
		_ = GatherBuddy.Config.AutoGatherConfig.LandingDistance;
		Vector3 player = Player.Position;
		bool isEnabled;
		List<Vector3> source;
		if (_navState.flying && _navState.stage == PathfindingStage.Done && !Dalamud.Conditions[(ConditionFlag)81] && (source = VNavmesh.Path.ListWaypoints()).Count < _navState.landWP)
		{
			source = source.ToList();
			VNavmesh.Path.Stop();
			VNavmesh.Path.MoveTo(source, arg2: false);
			_navState.flying = false;
			Dismount();
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(46, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Switching to ground movement, ");
				builder.AppendFormatted(source.Count);
				builder.AppendLiteral(" waypoints left.");
			}
			logger.Debug(builder);
		}
		else if (_navState.flying && _navState.mountingUp && Dalamud.Conditions[(ConditionFlag)4])
		{
			source = VNavmesh.Path.ListWaypoints().SkipWhile((Vector3 p) => Vector2.DistanceSquared(player.AsVector2(), p.AsVector2()) < 16f).ToList();
			VNavmesh.Path.Stop();
			VNavmesh.Path.MoveTo(source, arg2: true);
			_navState.mountingUp = false;
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(46, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("Switching to flying movement, ");
				builder2.AppendFormatted(source.Count);
				builder2.AppendLiteral(" waypoints left.");
			}
			logger2.Debug(builder2);
		}
		else
		{
			if (_navState.task == null || _navState.cts == null || !_navState.task.IsCompleted)
			{
				return;
			}
			Logger log;
			try
			{
				source = _navState.task.Result;
			}
			catch (Exception ex)
			{
				log = GatherBuddy.Log;
				Logger logger3 = log;
				Logger.ErrorInterpolatedStringHandler builder3 = new Logger.ErrorInterpolatedStringHandler(37, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder3.AppendLiteral("Pathfinding task threw an exception: ");
					builder3.AppendFormatted(ex.Message);
				}
				logger3.Error(builder3);
				StopNavigation();
				_advancedUnstuck.Force();
				return;
			}
			_navState.cts.Dispose();
			_navState.task = null;
			_navState.cts = null;
			if (source.Count == 0)
			{
				if (_navState.direct || _navState.stage == PathfindingStage.FallbackDirectPathfinding)
				{
					GatherBuddy.Log.Error("VNavmesh failed to find a path.");
					StopNavigation();
					_advancedUnstuck.Force();
				}
				else if (_navState.stage == PathfindingStage.InitialCombinedPathfinding)
				{
					GatherBuddy.Log.Debug("VNavmesh failed to find a combined path, falling back to direct path.");
					_navState.stage++;
					_navState.cts = new CancellationTokenSource();
					_navState.task = VNavmesh.Nav.PathfindCancelable(player, _navState.destination, _navState.flying, _navState.cts.Token);
				}
				else if (_navState.stage != PathfindingStage.RetryCombinedPathfinding)
				{
					log = GatherBuddy.Log;
					Logger logger4 = log;
					Logger.ErrorInterpolatedStringHandler builder4 = new Logger.ErrorInterpolatedStringHandler(46, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder4.AppendLiteral("BUG: Pathfinding failure at unexpected stage ");
						builder4.AppendFormatted(_navState.stage);
						builder4.AppendLiteral(".");
					}
					logger4.Error(builder4);
					AbortAutoGather();
				}
				return;
			}
			string t = "unknown";
			if (_navState.direct)
			{
				t = "direct";
			}
			else
			{
				switch (_navState.stage)
				{
				case PathfindingStage.InitialCombinedPathfinding:
				case PathfindingStage.RetryCombinedPathfinding:
				{
					t = "combined";
					_navState.stage = PathfindingStage.Done;
					List<Vector3> list = source;
					Vector3 landWP = list[list.Count - 1];
					source.RemoveAt(source.Count - 1);
					_navState.landWP = source.Count - source.FindLastIndex((Vector3 x) => x == landWP);
					break;
				}
				case PathfindingStage.FallbackDirectPathfinding:
					t = "fallback direct";
					_navState.stage++;
					break;
				}
			}
			if (IsPathing)
			{
				RemovePassedWaypoints(source);
			}
			VNavmesh.Path.Stop();
			VNavmesh.Path.MoveTo(source, _navState.flying && !_navState.mountingUp);
			log = GatherBuddy.Log;
			Logger logger5 = log;
			Logger.DebugInterpolatedStringHandler builder5 = new Logger.DebugInterpolatedStringHandler(46, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder5.AppendLiteral("VNavmesh started moving via ");
				builder5.AppendFormatted(t);
				builder5.AppendLiteral(" path, ");
				builder5.AppendFormatted(source.Count);
				builder5.AppendLiteral(" waypoints.");
			}
			logger5.Debug(builder5);
		}
		static void RemovePassedWaypoints(List<Vector3> path)
		{
			Vector3 position = Player.Position;
			Vector3 vector = path[path.Count - 1];
			Vector3 value = new Vector3(vector.X - position.X, 0f, vector.Z - position.Z);
			if (!(value.LengthSquared() < 1f))
			{
				value = Vector3.Normalize(value);
				int i;
				for (i = 0; i < path.Count; i++)
				{
					Vector3 vector2 = new Vector3(path[i].X - position.X, 0f, path[i].Z - position.Z);
					if (Vector3.Dot(value, vector2) > 0f)
					{
						break;
					}
				}
				path.RemoveRange(0, i);
			}
		}
	}

	private unsafe void Dismount()
	{
		((ActionManager)ActionManager.Instance()).UseAction((ActionType)5, 23u, 3758096384uL, 0u, (UseActionMode)0, 0u, (bool*)null);
	}

	private static async Task<List<Vector3>> FindCombinedPath(Vector3 player, Vector3 target, float landingDistance, bool flying, CancellationToken token)
	{
		Vector3? vector = (flying ? VNavmesh.Query.Mesh.PointOnFloor(player, arg2: false, 5f) : new Vector3?(player));
		if (!vector.HasValue)
		{
			return new List<Vector3>();
		}
		List<Vector3> groundPath = await VNavmesh.Nav.PathfindCancelable(vector.Value, target, arg3: false, token);
		if (groundPath.Count == 0)
		{
			return new List<Vector3>();
		}
		int n = FindIntersection(groundPath, target, landingDistance);
		Vector3 arg = GetPointAtRadius(groundPath[n], groundPath[n + 1], target, landingDistance);
		Vector3? vector2 = VNavmesh.Query.Mesh.NearestPoint(arg, landingDistance, 10f);
		if (!vector2.HasValue)
		{
			return new List<Vector3>();
		}
		if (Math.Abs(target.Y - vector2.Value.Y) > 10f)
		{
			return new List<Vector3>();
		}
		List<Vector3> list = await VNavmesh.Nav.PathfindCancelable(player, vector2.Value, arg3: true, token);
		if (list.Count == 0)
		{
			return new List<Vector3>();
		}
		if (list.Count > 1)
		{
			if (Vector3.DistanceSquared(list[list.Count - 1], list[list.Count - 2]) < 0.01f)
			{
				list.RemoveAt(list.Count - 1);
			}
		}
		arg = list[list.Count - 1];
		list.AddRange(groundPath.Skip(n + 1));
		list.Add(arg);
		return list;
		static int FindIntersection(List<Vector3> wp, Vector3 p, float radius)
		{
			float num = radius * radius;
			for (int num2 = wp.Count - 2; num2 > 0; num2--)
			{
				if (Vector3.DistanceSquared(wp[num2], p) > num)
				{
					return num2;
				}
			}
			return 0;
		}
		static Vector3 GetPointAtRadius(Vector3 p1, Vector3 p2, Vector3 vector5, float radius)
		{
			Vector2 vector3 = (p2 - p1).ToVector2();
			Vector2 vector4 = (p1 - vector5).ToVector2();
			float num = Vector2.Dot(vector3, vector3);
			float num2 = 2f * Vector2.Dot(vector4, vector3);
			float num3 = Vector2.Dot(vector4, vector4) - radius * radius;
			float num4 = num2 * num2 - 4f * num * num3;
			if (num4 < 0f)
			{
				return p1;
			}
			num4 = (float)Math.Sqrt(num4);
			float num5 = (0f - num2 - num4) / (2f * num);
			float num6 = (0f - num2 + num4) / (2f * num);
			float num7 = ((num5 >= 0f && num5 <= 1f) ? num5 : num6);
			return p1 + (p2 - p1) * num7;
		}
	}

	private static Vector3 GetCorrectedDestination(in Vector3 destination, in Vector3 player, uint? nodeId)
	{
		bool isEnabled;
		if (!GatherBuddy.Config.AutoGatherConfig.DisableRandomLandingPositions && nodeId.HasValue && AutoOffsets.TryGetRandomOffset(nodeId.Value, in destination, in player, out var offset))
		{
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(60, 4, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Using auto-offset for node ");
				builder.AppendFormatted(nodeId.Value);
				builder.AppendLiteral(": ");
				builder.AppendFormatted(offset);
				builder.AppendLiteral(". Distance to node: ");
				builder.AppendFormatted(Vector2.Distance(offset.ToVector2(), destination.ToVector2()), "F2");
				builder.AppendLiteral("y, angle: ");
				builder.AppendFormatted(Math.Acos(Vector2.Dot(Vector2.Normalize((player - destination).ToVector2()), Vector2.Normalize((offset - destination).ToVector2()))) * 180.0 / Math.PI, "F1");
				builder.AppendLiteral("°");
			}
			logger.Debug(builder);
			return offset;
		}
		try
		{
			if (WorldData.NodeOffsets.TryGetValue(destination, out offset))
			{
				offset = VNavmesh.Query.Mesh.NearestPoint(offset, 3f, 2.5f) ?? offset;
				float t;
				if ((t = Vector2.Distance(offset.ToVector2(), destination.ToVector2())) > 3f)
				{
					Logger log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.WarningInterpolatedStringHandler builder2 = new Logger.WarningInterpolatedStringHandler(113, 2, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("Offset is ignored because the horizontal separation ");
						builder2.AppendFormatted(t);
						builder2.AppendLiteral(" is too large after correcting for mesh. Maximum allowed is ");
						builder2.AppendFormatted(3f);
						builder2.AppendLiteral(".");
					}
					logger2.Warning(builder2);
				}
				else
				{
					if (!((t = Math.Abs(offset.Y - destination.Y)) > 2.5f))
					{
						return offset;
					}
					Logger log = GatherBuddy.Log;
					Logger logger3 = log;
					Logger.WarningInterpolatedStringHandler builder3 = new Logger.WarningInterpolatedStringHandler(111, 2, log, out isEnabled);
					if (isEnabled)
					{
						builder3.AppendLiteral("Offset is ignored because the vertical separation ");
						builder3.AppendFormatted(t);
						builder3.AppendLiteral(" is too large after correcting for mesh. Maximum allowed is ");
						builder3.AppendFormatted(2.5f);
						builder3.AppendLiteral(".");
					}
					logger3.Warning(builder3);
				}
			}
		}
		catch (Exception)
		{
		}
		return destination;
	}

	private void MoveToFishingSpot(Vector3 position, Angle angle)
	{
		Navigate(position, ShouldFly(position));
	}

	public static Aetheryte? FindClosestAetheryte(ILocation location)
	{
		Aetheryte aetheryte = location.ClosestAetheryte;
		Territory territory = location.Territory;
		uint item = ForcedAetherytes.ZonesWithoutAetherytes.FirstOrDefault(((uint ZoneId, uint AetheryteId) x) => x.ZoneId == territory.Id).AetheryteId;
		if (item != 0)
		{
			territory = GatherBuddy.GameData.Aetherytes[item].Territory;
		}
		if (aetheryte == null || !Teleporter.IsAttuned(aetheryte.Id) || aetheryte.Territory != territory)
		{
			aetheryte = (from a in territory.Aetherytes
				where Teleporter.IsAttuned(a.Id)
				orderby a.WorldDistance(territory.Id, location.IntegralXCoord, location.IntegralYCoord)
				select a).FirstOrDefault();
		}
		return aetheryte;
	}

	private bool MoveToTerritory(ILocation location)
	{
		Aetheryte aetheryte = FindClosestAetheryte(location);
		if (aetheryte == null)
		{
			Communicator.PrintError("Couldn't find an attuned aetheryte to teleport to.");
			return false;
		}
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(33, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("[MoveToTerritory] Teleporting to ");
			builder.AppendFormatted(aetheryte.Name);
		}
		log.Debug(builder);
		EnqueueActionWithDelay(delegate
		{
			Teleporter.Teleport(aetheryte.Id);
		});
		TaskManager.Enqueue(() => Dalamud.Conditions[(ConditionFlag)45]);
		TaskManager.Enqueue(() => !Dalamud.Conditions[(ConditionFlag)45]);
		TaskManager.DelayNext(1500);
		return true;
	}

	private bool HasReducibleItems()
	{
		//IL_00c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cb: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f7: Unknown result type (might be due to invalid IL or missing references)
		//IL_0122: Unknown result type (might be due to invalid IL or missing references)
		//IL_0127: Unknown result type (might be due to invalid IL or missing references)
		if (!GatherBuddy.Config.AutoGatherConfig.DoReduce || Dalamud.Conditions[(ConditionFlag)4])
		{
			return false;
		}
		bool isEnabled;
		if (!QuestManager.IsQuestComplete(67633u))
		{
			if (!_autoRetainerMultiModeEnabled && string.IsNullOrEmpty(_originalCharacterNameWorld))
			{
				GatherBuddy.Config.AutoGatherConfig.DoReduce = false;
				Communicator.PrintError("[GatherBuddyReborn] Aetherial reduction is enabled, but the relevant quest has not been completed yet. The feature has been disabled.");
			}
			Logger log = GatherBuddy.Log;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(89, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[Reduction] Skipping reduction - quest not complete. AR MultiMode: ");
				builder.AppendFormatted(_autoRetainerMultiModeEnabled);
				builder.AppendLiteral(", Original Character: ");
				builder.AppendFormatted(_originalCharacterNameWorld ?? "null");
			}
			log.Debug(builder);
			return false;
		}
		foreach (GameInventoryItem currentInventoryItem in ItemHelper.GetCurrentInventoryItems())
		{
			GameInventoryItem current = currentInventoryItem;
			if (!((GameInventoryItem)(ref current)).IsCollectable)
			{
				continue;
			}
			Item itemData;
			if (GatherBuddy.GameData.Gatherables.TryGetValue(((GameInventoryItem)(ref current)).BaseItemId, out Gatherable value))
			{
				itemData = value.ItemData;
				if (((Item)(ref itemData)).AetherialReduce != 0)
				{
					isEnabled = true;
					return isEnabled;
				}
			}
			if (GatherBuddy.GameData.Fishes.TryGetValue(((GameInventoryItem)(ref current)).BaseItemId, out global::GatherBuddy.Classes.Fish value2))
			{
				itemData = value2.ItemData;
				if (((Item)(ref itemData)).AetherialReduce != 0)
				{
					isEnabled = true;
					return isEnabled;
				}
			}
		}
		return false;
	}

	private unsafe void ReduceItems(bool reduceAll, Action? onComplete = null)
	{
		AutoStatus = "Aetherial reduction";
		int executionDelay = (int)GatherBuddy.Config.AutoGatherConfig.ExecutionDelay;
		TaskManager.Enqueue((Action)StopNavigation, (string?)null);
		if (PurifyItemSelectorAddon == null)
		{
			EnqueueActionWithDelay(delegate
			{
				((ActionManager)ActionManager.Instance()).UseAction((ActionType)5, 21u, 3758096384uL, 0u, (UseActionMode)0, 0u, (bool*)null);
			});
			TaskManager.DelayNext(500);
		}
		TaskManager.Enqueue((Func<bool?>)ReduceFirstItem, 3000, abortOnTimeout: true, "Reduce first item");
		TaskManager.Enqueue(() => !Dalamud.Conditions[(ConditionFlag)39], 5000, abortOnTimeout: true, "Wait until first item reduction is complete");
		TaskManager.DelayNext(executionDelay);
		TaskManager.Enqueue((Func<bool?>)StartAutoReduction, 1000, abortOnTimeout: true, "Start auto reduction");
		TaskManager.Enqueue(() => !Dalamud.Conditions[(ConditionFlag)39], 180000, abortOnTimeout: true, "Wait until all items have been reduced");
		TaskManager.DelayNext(executionDelay);
		TaskManager.Enqueue(delegate
		{
			EnqueueActionWithDelay(delegate
			{
				AtkUnitBase* purifyResultAddon = PurifyResultAddon;
				if (purifyResultAddon != null)
				{
					Callback.Fire(purifyResultAddon, true, -1);
				}
			});
			if (reduceAll && HasReducibleItems())
			{
				ReduceItems(reduceAll: true, onComplete);
			}
			else
			{
				EnqueueActionWithDelay(delegate
				{
					AtkUnitBase* purifyItemSelectorAddon = PurifyItemSelectorAddon;
					if (purifyItemSelectorAddon != null)
					{
						Callback.Fire(purifyItemSelectorAddon, true, -1);
					}
				});
				if (onComplete != null)
				{
					TaskManager.Enqueue(delegate
					{
						onComplete();
					});
				}
			}
		});
	}

	private unsafe bool? ReduceFirstItem()
	{
		AtkUnitBase* purifyItemSelectorAddon = PurifyItemSelectorAddon;
		if (purifyItemSelectorAddon == null)
		{
			return false;
		}
		Callback.Fire(purifyItemSelectorAddon, true, 12, 0u);
		return true;
	}

	private unsafe bool? StartAutoReduction()
	{
		AtkUnitBase* purifyResultAddon = PurifyResultAddon;
		if (purifyResultAddon == null)
		{
			return false;
		}
		new AddonMaster.PurifyResult(purifyResultAddon).Automatic();
		return true;
	}

	private unsafe Item? EquipmentNeedingRepair()
	{
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		int num = (GatherBuddy.Config.AutoGatherConfig.DoRepair ? GatherBuddy.Config.AutoGatherConfig.RepairThreshold : 5);
		InventoryContainer* inventoryContainer = ((InventoryManager)InventoryManager.Instance()).GetInventoryContainer((InventoryType)1000);
		for (int i = 0; i < ((InventoryContainer)inventoryContainer).Size; i++)
		{
			InventoryItem* inventorySlot = ((InventoryContainer)inventoryContainer).GetInventorySlot(i);
			if (inventorySlot != null && ((InventoryItem)inventorySlot).ItemId != 0 && ((InventoryItem)inventorySlot).Condition / 300 <= num)
			{
				return Dalamud.GameData.Excel.GetSheet<Item>((Language?)null, (string)null).GetRow(((InventoryItem)inventorySlot).ItemId);
			}
		}
		return null;
	}

	private unsafe bool HasRepairJob(Item itemToRepair)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		if (((Item)(ref itemToRepair)).ClassJobRepair.RowId != 0)
		{
			Span<short> classJobLevels = ((PlayerState)PlayerState.Instance()).ClassJobLevels;
			ExcelSheet<ClassJob> excelSheet = Dalamud.GameData.GetExcelSheet<ClassJob>((ClientLanguage?)null, (string)null);
			int index;
			if (excelSheet == null)
			{
				index = 0;
			}
			else
			{
				ClassJob row = excelSheet.GetRow(((Item)(ref itemToRepair)).ClassJobRepair.RowId);
				index = ((ClassJob)(ref row)).ExpArrayIndex;
			}
			short num = classJobLevels[index];
			if (Math.Max(1, ((Item)(ref itemToRepair)).LevelEquip - 10) <= num)
			{
				return true;
			}
		}
		return false;
	}

	private bool HasDarkMatter(Item itemToRepair)
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		//IL_002b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_005d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0062: Unknown result type (might be due to invalid IL or missing references)
		Enumerator<ItemRepairResource> enumerator = Dalamud.GameData.Excel.GetSheet<ItemRepairResource>((Language?)null, (string)null).GetEnumerator();
		try
		{
			while (enumerator.MoveNext())
			{
				ItemRepairResource current = enumerator.Current;
				uint rowId = ((ItemRepairResource)(ref current)).Item.RowId;
				ItemRepairResource value = ((Item)(ref itemToRepair)).ItemRepair.Value;
				if (rowId >= ((ItemRepairResource)(ref value)).Item.RowId && GetInventoryItemCount(((ItemRepairResource)(ref current)).Item.RowId) > 0)
				{
					return true;
				}
			}
		}
		finally
		{
			((IDisposable)enumerator/*cast due to .constrained prefix*/).Dispose();
		}
		return false;
	}

	private unsafe bool RepairIfNeeded()
	{
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		if (!Dalamud.Conditions[(ConditionFlag)4])
		{
			uint job = Player.Job;
			if (job == 16 || job == 17 || job == 18)
			{
				Item? val = EquipmentNeedingRepair();
				if (!val.HasValue)
				{
					return false;
				}
				if (!GatherBuddy.Config.AutoGatherConfig.DoRepair)
				{
					Communicator.PrintError("Your gear is almost broken. Repair it before enabling Auto-Gather.");
					AbortAutoGather("Repairs needed.");
					return true;
				}
				if (!HasRepairJob(val.Value))
				{
					AbortAutoGather("Repairs needed, but no repair job found.");
					return true;
				}
				if (!HasDarkMatter(val.Value))
				{
					AbortAutoGather("Repairs needed, but no dark matter found.");
					return true;
				}
				AutoStatus = "Repairing...";
				StopNavigation();
				int executionDelay = (int)GatherBuddy.Config.AutoGatherConfig.ExecutionDelay;
				if (RepairAddon == null)
				{
					((ActionManager)ActionManager.Instance()).UseAction((ActionType)5, 6u, 3758096384uL, 0u, (UseActionMode)0, 0u, (bool*)null);
				}
				TaskManager.Enqueue(() => RepairAddon != null, 1000, abortOnTimeout: true, "Wait until repair menu is ready.");
				TaskManager.DelayNext(executionDelay);
				TaskManager.Enqueue(delegate
				{
					AddonRepair* repairAddon = RepairAddon;
					if (repairAddon != null)
					{
						GatherBuddy.Log.Debug("[Repair] Clicking RepairAll button");
						new AddonMaster.Repair(repairAddon).RepairAll();
					}
				}, 1000, "Repairing all.");
				TaskManager.Enqueue(() => SelectYesnoAddon != null, 1000, abortOnTimeout: true, "Wait until YesnoAddon is ready.");
				TaskManager.DelayNext(executionDelay);
				TaskManager.Enqueue(delegate
				{
					AddonSelectYesno* selectYesnoAddon = SelectYesnoAddon;
					if (selectYesnoAddon != null)
					{
						Callback.Fire(&((AddonSelectYesno)selectYesnoAddon).AtkUnitBase, true, 0);
					}
				}, 1000, "Confirm repairs.");
				TaskManager.Enqueue(() => !Dalamud.Conditions[(ConditionFlag)39], 5000, "Wait for repairs.");
				TaskManager.DelayNext(executionDelay);
				TaskManager.Enqueue(delegate
				{
					AddonRepair* repairAddon = RepairAddon;
					if (repairAddon != null)
					{
						Callback.Fire(&((AddonRepair)repairAddon).AtkUnitBase, true, -1);
					}
				}, 1000, abortOnTimeout: true, "Close repair menu.");
				TaskManager.DelayNext(1000);
				TaskManager.Enqueue(delegate
				{
					AtkUnitBase* addon = GetAddon<AtkUnitBase>("RepairAuto");
					if (addon == null || !((AtkUnitBase)addon).IsVisible)
					{
						return true;
					}
					GatherBuddy.Log.Debug("[Repair] RepairAuto window still visible, closing it");
					((AtkUnitBase)addon).Close(true);
					return true;
				}, 3000, "Wait for RepairAuto window to close or force close it.");
				TaskManager.DelayNext(executionDelay);
				return true;
			}
		}
		return false;
	}

	private unsafe bool RepairIfNeededForFishing()
	{
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c4: Unknown result type (might be due to invalid IL or missing references)
		if (Dalamud.Conditions[(ConditionFlag)4] || Player.Job != 18)
		{
			return false;
		}
		Item? val = EquipmentNeedingRepair();
		if (!val.HasValue)
		{
			_lastRepairTime = DateTime.MinValue;
			return false;
		}
		if (GatherBuddy.Config.AutoGatherConfig.DeferRepairDuringFishingBuffs && (IsFishing || HasActiveFishingBuff()))
		{
			return false;
		}
		if ((DateTime.Now - _lastRepairTime).TotalSeconds < 5.0)
		{
			return false;
		}
		if (!GatherBuddy.Config.AutoGatherConfig.DoRepair)
		{
			Communicator.PrintError("Your gear is almost broken. Repair it before enabling Auto-Gather.");
			AbortAutoGather("Repairs needed.");
			return true;
		}
		if (!HasRepairJob(val.Value))
		{
			AbortAutoGather("Repairs needed, but no repair job found.");
			return true;
		}
		if (!HasDarkMatter(val.Value))
		{
			AbortAutoGather("Repairs needed, but no dark matter found.");
			return true;
		}
		AutoStatus = "Repairing...";
		_lastRepairTime = DateTime.Now;
		int executionDelay = (int)GatherBuddy.Config.AutoGatherConfig.ExecutionDelay;
		TaskManager.Enqueue((Action)StopNavigation, (string?)null);
		if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
		{
			TaskManager.Enqueue(delegate
			{
				AutoHook.SetPluginState?.Invoke(obj: false);
				AutoHook.SetAutoStartFishing?.Invoke(obj: false);
			});
		}
		if (IsGathering || IsFishing)
		{
			QueueQuitFishingTasks();
			TaskManager.Enqueue(() => !IsFishing, 5000, "Wait until fishing stopped.");
		}
		if (RepairAddon == null)
		{
			EnqueueActionWithDelay(delegate
			{
				((ActionManager)ActionManager.Instance()).UseAction((ActionType)5, 6u, 3758096384uL, 0u, (UseActionMode)0, 0u, (bool*)null);
			});
		}
		TaskManager.Enqueue(() => RepairAddon != null, 1000, abortOnTimeout: true, "Wait until repair menu is ready.");
		TaskManager.DelayNext(executionDelay);
		TaskManager.Enqueue(delegate
		{
			AddonRepair* repairAddon = RepairAddon;
			if (repairAddon != null)
			{
				new AddonMaster.Repair(repairAddon).RepairAll();
			}
		}, 1000, "Repairing all.");
		TaskManager.Enqueue(() => SelectYesnoAddon != null, 1000, abortOnTimeout: true, "Wait until YesnoAddon is ready.");
		TaskManager.DelayNext(executionDelay);
		TaskManager.Enqueue(delegate
		{
			AddonSelectYesno* selectYesnoAddon = SelectYesnoAddon;
			if (selectYesnoAddon != null)
			{
				new AddonMaster.SelectYesno(selectYesnoAddon).Yes();
			}
		}, 1000, "Confirm repairs.");
		TaskManager.Enqueue(() => !Dalamud.Conditions[(ConditionFlag)39], 5000, "Wait for repairs.");
		TaskManager.DelayNext(executionDelay);
		TaskManager.Enqueue(delegate
		{
			AddonRepair* repairAddon = RepairAddon;
			if (repairAddon != null)
			{
				Callback.Fire(&((AddonRepair)repairAddon).AtkUnitBase, true, -1);
			}
		}, 1000, abortOnTimeout: true, "Close repair menu.");
		TaskManager.DelayNext(1000);
		TaskManager.Enqueue(delegate
		{
			AtkUnitBase* addon = GetAddon<AtkUnitBase>("RepairAuto");
			if (addon == null || !((AtkUnitBase)addon).IsVisible)
			{
				return true;
			}
			GatherBuddy.Log.Debug("[Repair] RepairAuto window still visible, closing it");
			((AtkUnitBase)addon).Close(true);
			return true;
		}, 3000, "Wait for RepairAuto window to close or force close it.");
		TaskManager.DelayNext(executionDelay);
		TaskManager.Enqueue(delegate
		{
			if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
			{
				AutoHook.SetPluginState?.Invoke(obj: true);
				AutoHook.SetAutoStartFishing?.Invoke(obj: true);
			}
		});
		return true;
	}

	public unsafe void SnapshotSpearfishingInventory(IEnumerable<global::GatherBuddy.Classes.Fish> fishToTrack)
	{
		_spearfishingInventorySnapshot.Clear();
		InventoryManager* ptr = InventoryManager.Instance();
		foreach (global::GatherBuddy.Classes.Fish item in fishToTrack)
		{
			int inventoryItemCount = ((InventoryManager)ptr).GetInventoryItemCount(item.ItemId, false, false, false, (short)0);
			_spearfishingInventorySnapshot[item.ItemId] = inventoryItemCount;
		}
	}

	public unsafe void UpdateSpearfishingCatches()
	{
		//IL_00f6: Unknown result type (might be due to invalid IL or missing references)
		if (_spearfishingInventorySnapshot.Count == 0)
		{
			if (_spawnRequirementsMetCache.Any((KeyValuePair<uint, bool> kvp) => kvp.Value))
			{
				ClearSpearfishingSessionData();
			}
			return;
		}
		InventoryManager* ptr = InventoryManager.Instance();
		foreach (KeyValuePair<uint, int> item in _spearfishingInventorySnapshot)
		{
			item.Deconstruct(out var key, out var value);
			uint num = key;
			int num2 = value;
			int num3 = ((InventoryManager)ptr).GetInventoryItemCount(num, false, false, false, (short)0) - num2;
			if (num3 > 0)
			{
				if (!SpearfishingSessionCatches.ContainsKey(num))
				{
					SpearfishingSessionCatches[num] = 0;
				}
				Dictionary<uint, int> spearfishingSessionCatches = SpearfishingSessionCatches;
				key = num;
				spearfishingSessionCatches[key] += num3;
				_spawnRequirementsMetCache.Clear();
				global::GatherBuddy.Classes.Fish value2;
				string t = (GatherBuddy.GameData.Fishes.TryGetValue(num, out value2) ? value2.Name[GatherBuddy.Language] : num.ToString());
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(41, 3, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[Spearfishing] Caught ");
					builder.AppendFormatted(num3);
					builder.AppendLiteral("x ");
					builder.AppendFormatted(t);
					builder.AppendLiteral(", session total: ");
					builder.AppendFormatted(SpearfishingSessionCatches[num]);
				}
				log.Information(builder);
			}
		}
		_spearfishingInventorySnapshot.Clear();
	}

	public bool AreSpawnRequirementsMet(FishingSpot shadowNode)
	{
		//IL_00f8: Unknown result type (might be due to invalid IL or missing references)
		if (!shadowNode.IsShadowNode || shadowNode.SpawnRequirements.Count == 0)
		{
			return true;
		}
		bool isEnabled;
		Logger log;
		if (!IsGathering && _spawnRequirementsMetCache.TryGetValue(shadowNode.Id, out var value))
		{
			log = GatherBuddy.Log;
			Logger logger = log;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(65, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[Spearfishing] Using cached requirement status for shadow node ");
				builder.AppendFormatted(shadowNode.Id);
				builder.AppendLiteral(": ");
				builder.AppendFormatted(value);
			}
			logger.Debug(builder);
			return value;
		}
		bool flag = true;
		foreach (SpawnRequirement spawnRequirement in shadowNode.SpawnRequirements)
		{
			int valueOrDefault = SpearfishingSessionCatches.GetValueOrDefault(spawnRequirement.RequiredFish.ItemId, 0);
			global::GatherBuddy.Classes.Fish value2;
			string t = (GatherBuddy.GameData.Fishes.TryGetValue(spawnRequirement.RequiredFish.ItemId, out value2) ? value2.Name[GatherBuddy.Language] : spawnRequirement.RequiredFish.ItemId.ToString());
			log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(45, 3, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[Spearfishing] Requirement check: ");
				builder2.AppendFormatted(t);
				builder2.AppendLiteral(" - caught ");
				builder2.AppendFormatted(valueOrDefault);
				builder2.AppendLiteral("/");
				builder2.AppendFormatted(spawnRequirement.Count);
			}
			logger2.Debug(builder2);
			if (valueOrDefault < spawnRequirement.Count)
			{
				flag = false;
				break;
			}
		}
		log = GatherBuddy.Log;
		Logger logger3 = log;
		Logger.DebugInterpolatedStringHandler builder3 = new Logger.DebugInterpolatedStringHandler(50, 2, log, out isEnabled);
		if (isEnabled)
		{
			builder3.AppendLiteral("[Spearfishing] Requirements met for shadow node ");
			builder3.AppendFormatted(shadowNode.Id);
			builder3.AppendLiteral(": ");
			builder3.AppendFormatted(flag);
		}
		logger3.Debug(builder3);
		if (!IsGathering)
		{
			_spawnRequirementsMetCache[shadowNode.Id] = flag;
		}
		return flag;
	}

	public void ClearSpearfishingSessionData()
	{
		SpearfishingSessionCatches.Clear();
		_spearfishingInventorySnapshot.Clear();
		_spawnRequirementsMetCache.Clear();
		ref GatherTarget? currentAutoHookTarget = ref _currentAutoHookTarget;
		if (currentAutoHookTarget.HasValue && currentAutoHookTarget.GetValueOrDefault().Fish?.IsSpearFish == true)
		{
			CleanupAutoHook();
		}
	}

	private unsafe void DoMateriaExtraction()
	{
		if (!QuestManager.IsQuestComplete(66174u))
		{
			GatherBuddy.Config.AutoGatherConfig.DoMaterialize = false;
			Communicator.PrintError("[GatherBuddy Reborn] Materia Extraction enabled but relevant quest not complete yet. Feature disabled.");
			return;
		}
		if (MaterializeAddon == null)
		{
			StopNavigation();
			EnqueueActionWithDelay(delegate
			{
				((ActionManager)ActionManager.Instance()).UseAction((ActionType)5, 14u, 3758096384uL, 0u, (UseActionMode)0, 0u, (bool*)null);
			});
			TaskManager.Enqueue(() => MaterializeAddon != null, "MaterializeAddon != null");
			return;
		}
		EnqueueActionWithDelay(delegate
		{
			AddonMaterializeDialog* materializeAddon = MaterializeAddon;
			if (materializeAddon != null)
			{
				Callback.Fire(&((AddonMaterializeDialog)materializeAddon).AtkUnitBase, true, 2, 0);
			}
		});
		TaskManager.Enqueue(() => !Dalamud.Conditions[(ConditionFlag)39], "!Dalamud.Conditions[ConditionFlag.Occupied39]");
		EnqueueActionWithDelay(delegate
		{
		});
		if (SpiritbondMax != 1)
		{
			return;
		}
		EnqueueActionWithDelay(delegate
		{
			AddonMaterializeDialog* materializeAddon = MaterializeAddon;
			if (materializeAddon != null)
			{
				Callback.Fire(&((AddonMaterializeDialog)materializeAddon).AtkUnitBase, true, -1);
			}
		});
	}

	private bool IsBlacklisted(Vector3 g)
	{
		if (GatherBuddy.Config.AutoGatherConfig.BlacklistedNodesByTerritoryId.TryGetValue(Dalamud.ClientState.TerritoryType, out List<Vector3> value))
		{
			return value.Contains(g);
		}
		return false;
	}

	public unsafe bool ShouldFly(Vector3 destination)
	{
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		if (Dalamud.Conditions[(ConditionFlag)77] || Dalamud.Conditions[(ConditionFlag)81])
		{
			return true;
		}
		if (GatherBuddy.Config.AutoGatherConfig.ForceWalking || Dalamud.Objects.LocalPlayer == null)
		{
			return false;
		}
		if (Diadem.IsInside)
		{
			return Vector3.Distance(((IGameObject)Dalamud.Objects.LocalPlayer).Position, destination) >= GatherBuddy.Config.AutoGatherConfig.MountUpDistance;
		}
		ushort territoryType = Dalamud.ClientState.TerritoryType;
		ExcelSheet<TerritoryType> excelSheet = Dalamud.GameData.GameData.GetExcelSheet<TerritoryType>((Language?)null, (string)null);
		if (excelSheet == null)
		{
			return false;
		}
		PlayerState* ptr = PlayerState.Instance();
		if (ptr == null)
		{
			return false;
		}
		TerritoryType row = excelSheet.GetRow((uint)territoryType);
		uint rowId = ((TerritoryType)(ref row)).AetherCurrentCompFlgSet.RowId;
		if (rowId == 0)
		{
			return false;
		}
		if (((PlayerState)ptr).IsAetherCurrentZoneComplete(rowId))
		{
			return Vector3.Distance(((IGameObject)Dalamud.Objects.LocalPlayer).Position, destination) >= GatherBuddy.Config.AutoGatherConfig.MountUpDistance;
		}
		return false;
	}

	private unsafe static T* GetAddon<T>(string name) where T : unmanaged
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		AtkUnitBase* ptr = (AtkUnitBase*)AtkUnitBasePtr.op_Implicit(Dalamud.GameGui.GetAddonByName(name, 1));
		if (ptr != null && ((AtkUnitBase)ptr).IsFullyLoaded() && ((AtkUnitBase)ptr).IsReady)
		{
			return (T*)ptr;
		}
		return null;
	}

	private bool LocationMatchesJob(ILocation loc)
	{
		return loc.GatheringType.ToGroup() == JobAsGatheringType;
	}

	private ConfigPreset MatchConfigPreset(Gatherable? item)
	{
		return _plugin.Interface.MatchConfigPreset(item);
	}

	private ConfigPreset MatchConfigPreset(global::GatherBuddy.Classes.Fish? item)
	{
		return _plugin.Interface.MatchConfigPreset(item);
	}

	static AutoGather()
	{
		int num = 4;
		List<string> list = new List<string>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<string> span = CollectionsMarshal.AsSpan(list);
		int num2 = 0;
		span[num2] = "collectability of";
		num2++;
		span[num2] = "収集価値";
		num2++;
		span[num2] = "Sammlerwert";
		num2++;
		span[num2] = "Valeur de collection";
		CollectablePatterns = list;
		InventoryType[] array = new InventoryType[4];
		RuntimeHelpers.InitializeArray(array, (RuntimeFieldHandle)/*OpCode not supported: LdMemberToken*/);
		InventoryTypes = new global::_003C_003Ez__ReadOnlyArray<InventoryType>((InventoryType[])(object)array);
	}
}
