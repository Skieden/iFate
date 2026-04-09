using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using ElliLib.Log;
using GatherBuddy.Classes;
using GatherBuddy.Enums;
using GatherBuddy.Interfaces;
using Lumina.Excel.Sheets;
using Newtonsoft.Json;

namespace GatherBuddy.AutoGather;

public record ConfigPreset
{
	public record ActionConfig
	{
		public bool Enabled { get; set; } = true;

		public int MinGP
		{
			get
			{
				return minGP;
			}
			set
			{
				minGP = Math.Max(0, Math.Min(2000, value));
			}
		}

		public int MaxGP
		{
			get
			{
				return maxGP;
			}
			set
			{
				maxGP = Math.Max(0, Math.Min(2000, value));
			}
		}

		private int minGP;

		private int maxGP = 2000;

		[CompilerGenerated]
		protected virtual bool PrintMembers(StringBuilder builder)
		{
			RuntimeHelpers.EnsureSufficientExecutionStack();
			builder.Append("Enabled = ");
			builder.Append(Enabled.ToString());
			builder.Append(", MinGP = ");
			builder.Append(MinGP.ToString());
			builder.Append(", MaxGP = ");
			builder.Append(MaxGP.ToString());
			return true;
		}

		[CompilerGenerated]
		public override int GetHashCode()
		{
			return ((EqualityComparer<Type>.Default.GetHashCode(EqualityContract) * -1521134295 + EqualityComparer<int>.Default.GetHashCode(minGP)) * -1521134295 + EqualityComparer<int>.Default.GetHashCode(maxGP)) * -1521134295 + EqualityComparer<bool>.Default.GetHashCode(Enabled);
		}

		[CompilerGenerated]
		public virtual bool Equals(ActionConfig? other)
		{
			if ((object)this != other)
			{
				if ((object)other != null && EqualityContract == other.EqualityContract && EqualityComparer<int>.Default.Equals(minGP, other.minGP) && EqualityComparer<int>.Default.Equals(maxGP, other.maxGP))
				{
					return EqualityComparer<bool>.Default.Equals(Enabled, other.Enabled);
				}
				return false;
			}
			return true;
		}

		[CompilerGenerated]
		protected ActionConfig(ActionConfig original)
		{
			minGP = original.minGP;
			maxGP = original.maxGP;
			Enabled = original.Enabled;
		}

		public ActionConfig()
		{
		}
	}

	public record ActionConfigYieldBonus : ActionConfig
	{
		public int MinYieldBonus
		{
			get
			{
				return minYieldBonus;
			}
			set
			{
				minYieldBonus = Math.Max(1, Math.Min(3, value));
			}
		}

		private int minYieldBonus = 2;

		[CompilerGenerated]
		protected override bool PrintMembers(StringBuilder builder)
		{
			if (base.PrintMembers(builder))
			{
				builder.Append(", ");
			}
			builder.Append("MinYieldBonus = ");
			builder.Append(MinYieldBonus.ToString());
			return true;
		}
	}

	public record ActionConfigYieldTotal : ActionConfig
	{
		public int MinYieldTotal
		{
			get
			{
				return minYieldTotal;
			}
			set
			{
				minYieldTotal = Math.Max(1, Math.Min(30, value));
			}
		}

		private int minYieldTotal = 5;

		[CompilerGenerated]
		protected override bool PrintMembers(StringBuilder builder)
		{
			if (base.PrintMembers(builder))
			{
				builder.Append(", ");
			}
			builder.Append("MinYieldTotal = ");
			builder.Append(MinYieldTotal.ToString());
			return true;
		}
	}

	public record ActionConfigIntegrity : ActionConfig
	{
		public bool FirstStepOnly { get; set; } = true;

		public int MinIntegrity
		{
			get
			{
				return minIntegrity;
			}
			set
			{
				minIntegrity = Math.Max(1, Math.Min(10, value));
			}
		}

		private int minIntegrity = 6;

		[CompilerGenerated]
		protected override bool PrintMembers(StringBuilder builder)
		{
			if (base.PrintMembers(builder))
			{
				builder.Append(", ");
			}
			builder.Append("FirstStepOnly = ");
			builder.Append(FirstStepOnly.ToString());
			builder.Append(", MinIntegrity = ");
			builder.Append(MinIntegrity.ToString());
			return true;
		}

		[CompilerGenerated]
		public override int GetHashCode()
		{
			return (base.GetHashCode() * -1521134295 + EqualityComparer<int>.Default.GetHashCode(minIntegrity)) * -1521134295 + EqualityComparer<bool>.Default.GetHashCode(FirstStepOnly);
		}

		[CompilerGenerated]
		public virtual bool Equals(ActionConfigIntegrity? other)
		{
			if ((object)this != other)
			{
				if (base.Equals(other) && EqualityComparer<int>.Default.Equals(minIntegrity, other.minIntegrity))
				{
					return EqualityComparer<bool>.Default.Equals(FirstStepOnly, other.FirstStepOnly);
				}
				return false;
			}
			return true;
		}

		[CompilerGenerated]
		protected ActionConfigIntegrity(ActionConfigIntegrity original)
			: base(original)
		{
			minIntegrity = original.minIntegrity;
			FirstStepOnly = original.FirstStepOnly;
		}

		public ActionConfigIntegrity()
		{
		}
	}

	public record ActionConfigBoon : ActionConfigIntegrity
	{
		public int MinBoonChance
		{
			get
			{
				return minBoonChance;
			}
			set
			{
				minBoonChance = Math.Max(0, Math.Min(100, value));
			}
		}

		public int MaxBoonChance
		{
			get
			{
				return maxBoonChance;
			}
			set
			{
				maxBoonChance = Math.Max(0, Math.Min(100, value));
			}
		}

		private int minBoonChance;

		private int maxBoonChance = 100;

		[CompilerGenerated]
		protected override bool PrintMembers(StringBuilder builder)
		{
			if (base.PrintMembers(builder))
			{
				builder.Append(", ");
			}
			builder.Append("MinBoonChance = ");
			builder.Append(MinBoonChance.ToString());
			builder.Append(", MaxBoonChance = ");
			builder.Append(MaxBoonChance.ToString());
			return true;
		}
	}

	public record ActionConfigConsumable : ActionConfig
	{
		public uint ItemId { get; set; }
	}

	public record LevelRec
	{
		[JsonProperty(Order = 1)]
		public int Min
		{
			get
			{
				return min;
			}
			set
			{
				min = Math.Max(1, Math.Min(UseGlv ? 1000 : 100, value));
			}
		}

		[JsonProperty(Order = 1)]
		public int Max
		{
			get
			{
				return max;
			}
			set
			{
				max = Math.Max(1, Math.Min(UseGlv ? 1000 : 100, value));
			}
		}

		[JsonProperty(Order = 0)]
		public bool UseGlv { get; set; }

		private int min = 1;

		private int max = 100;

		[CompilerGenerated]
		protected virtual bool PrintMembers(StringBuilder builder)
		{
			RuntimeHelpers.EnsureSufficientExecutionStack();
			builder.Append("Min = ");
			builder.Append(Min.ToString());
			builder.Append(", Max = ");
			builder.Append(Max.ToString());
			builder.Append(", UseGlv = ");
			builder.Append(UseGlv.ToString());
			return true;
		}

		[CompilerGenerated]
		public override int GetHashCode()
		{
			return ((EqualityComparer<Type>.Default.GetHashCode(EqualityContract) * -1521134295 + EqualityComparer<int>.Default.GetHashCode(min)) * -1521134295 + EqualityComparer<int>.Default.GetHashCode(max)) * -1521134295 + EqualityComparer<bool>.Default.GetHashCode(UseGlv);
		}

		[CompilerGenerated]
		public virtual bool Equals(LevelRec? other)
		{
			if ((object)this != other)
			{
				if ((object)other != null && EqualityContract == other.EqualityContract && EqualityComparer<int>.Default.Equals(min, other.min) && EqualityComparer<int>.Default.Equals(max, other.max))
				{
					return EqualityComparer<bool>.Default.Equals(UseGlv, other.UseGlv);
				}
				return false;
			}
			return true;
		}

		[CompilerGenerated]
		protected LevelRec(LevelRec original)
		{
			min = original.min;
			max = original.max;
			UseGlv = original.UseGlv;
		}

		public LevelRec()
		{
		}
	}

	public record ItemTypeRec
	{
		public bool Crystals { get; set; } = true;

		public bool Collectables { get; set; } = true;

		public bool Other { get; set; } = true;

		public bool Fish { get; set; } = true;
	}

	public record NodeTypeRec
	{
		public bool Regular { get; set; } = true;

		public bool Unspoiled { get; set; } = true;

		public bool Legendary { get; set; } = true;

		public bool Ephemeral { get; set; } = true;

		public bool Clouded { get; set; } = true;
	}

	public record GatheringActionsRec
	{
		public ActionConfigYieldBonus Bountiful { get; init; } = new ActionConfigYieldBonus
		{
			MinGP = AutoGather.Actions.Bountiful.GpCost
		};

		public ActionConfigIntegrity Yield1 { get; init; } = new ActionConfigIntegrity
		{
			MinGP = AutoGather.Actions.Yield1.GpCost,
			Enabled = false
		};

		public ActionConfigIntegrity Yield2 { get; init; } = new ActionConfigIntegrity
		{
			MinGP = AutoGather.Actions.Yield2.GpCost
		};

		public ActionConfigYieldTotal SolidAge { get; init; } = new ActionConfigYieldTotal
		{
			MinGP = AutoGather.Actions.SolidAge.GpCost
		};

		public ActionConfigIntegrity TwelvesBounty { get; init; } = new ActionConfigIntegrity
		{
			MinGP = AutoGather.Actions.TwelvesBounty.GpCost
		};

		public ActionConfigIntegrity GivingLand { get; init; } = new ActionConfigIntegrity
		{
			MinGP = AutoGather.Actions.GivingLand.GpCost
		};

		public ActionConfigBoon Gift1 { get; init; } = new ActionConfigBoon
		{
			MinGP = AutoGather.Actions.Gift1.GpCost,
			Enabled = false,
			MaxBoonChance = 90
		};

		public ActionConfigBoon Gift2 { get; init; } = new ActionConfigBoon
		{
			MinGP = AutoGather.Actions.Gift2.GpCost,
			Enabled = false,
			MaxBoonChance = 70
		};

		public ActionConfigBoon Tidings { get; init; } = new ActionConfigBoon
		{
			MinGP = AutoGather.Actions.Tidings.GpCost,
			Enabled = false,
			MinBoonChance = 70
		};

		public GatheringActionsRec(GatheringActionsRec original)
		{
			Bountiful = original.Bountiful._003CClone_003E_0024();
			Yield1 = original.Yield1._003CClone_003E_0024();
			Yield2 = original.Yield2._003CClone_003E_0024();
			SolidAge = original.SolidAge._003CClone_003E_0024();
			TwelvesBounty = original.TwelvesBounty._003CClone_003E_0024();
			GivingLand = original.GivingLand._003CClone_003E_0024();
			Gift1 = original.Gift1._003CClone_003E_0024();
			Gift2 = original.Gift2._003CClone_003E_0024();
			Tidings = original.Tidings._003CClone_003E_0024();
		}

		public GatheringActionsRec()
		{
		}
	}

	public record CollectableActionsRec
	{
		public ActionConfig Scrutiny { get; init; } = new ActionConfig
		{
			MinGP = AutoGather.Actions.Scrutiny.GpCost
		};

		public ActionConfig Scour { get; init; } = new ActionConfig
		{
			MinGP = AutoGather.Actions.Scour.GpCost
		};

		public ActionConfig Brazen { get; init; } = new ActionConfig
		{
			MinGP = AutoGather.Actions.Brazen.GpCost
		};

		public ActionConfig Meticulous { get; init; } = new ActionConfig
		{
			MinGP = AutoGather.Actions.Meticulous.GpCost
		};

		public ActionConfig SolidAge { get; init; } = new ActionConfig
		{
			MinGP = AutoGather.Actions.SolidAge.GpCost
		};

		public CollectableActionsRec(CollectableActionsRec original)
		{
			Scrutiny = original.Scrutiny._003CClone_003E_0024();
			Scour = original.Scour._003CClone_003E_0024();
			Brazen = original.Brazen._003CClone_003E_0024();
			Meticulous = original.Meticulous._003CClone_003E_0024();
			SolidAge = original.SolidAge._003CClone_003E_0024();
		}

		public CollectableActionsRec()
		{
		}
	}

	public record ConsumablesRec
	{
		public ActionConfigConsumable Cordial { get; init; } = new ActionConfigConsumable
		{
			Enabled = false
		};

		public ActionConfigConsumable Food { get; init; } = new ActionConfigConsumable
		{
			Enabled = false
		};

		public ActionConfigConsumable Potion { get; init; } = new ActionConfigConsumable
		{
			Enabled = false
		};

		public ActionConfigConsumable Manual { get; init; } = new ActionConfigConsumable
		{
			Enabled = false
		};

		public ActionConfigConsumable SquadronManual { get; init; } = new ActionConfigConsumable
		{
			Enabled = false
		};

		public ActionConfigConsumable SquadronPass { get; init; } = new ActionConfigConsumable
		{
			Enabled = false
		};

		public ConsumablesRec(ConsumablesRec original)
		{
			Cordial = original.Cordial._003CClone_003E_0024();
			Food = original.Food._003CClone_003E_0024();
			Potion = original.Potion._003CClone_003E_0024();
			Manual = original.Manual._003CClone_003E_0024();
			SquadronManual = original.SquadronManual._003CClone_003E_0024();
			SquadronPass = original.SquadronPass._003CClone_003E_0024();
		}

		public ConsumablesRec()
		{
		}
	}

	public bool Enabled { get; set; }

	public string Name { get; set; } = string.Empty;

	public NodeTypeRec NodeType { get; init; } = new NodeTypeRec();

	public LevelRec ItemLevel { get; init; } = new LevelRec();

	public ItemTypeRec ItemType { get; init; } = new ItemTypeRec();

	public bool UseGivingLandOnCooldown { get; set; }

	public int GatherableMinGP
	{
		get
		{
			return gatherableMinGP;
		}
		set
		{
			gatherableMinGP = Math.Max(0, Math.Min(2000, value));
		}
	}

	public int CollectableMinGP
	{
		get
		{
			return collectableMinGP;
		}
		set
		{
			collectableMinGP = Math.Max(0, Math.Min(2000, value));
		}
	}

	public int CollectableActionsMinGP
	{
		get
		{
			return collectableActionsMinGP;
		}
		set
		{
			collectableActionsMinGP = Math.Max(0, Math.Min(2000, value));
		}
	}

	public bool CollectableAlwaysUseSolidAge { get; set; } = true;

	public bool CollectableManualScores { get; set; }

	public int CollectableTagetScore
	{
		get
		{
			return collectableTagetScore;
		}
		set
		{
			collectableTagetScore = Math.Max(0, Math.Min(1000, value));
		}
	}

	public int CollectableMinScore
	{
		get
		{
			return collectableMinScore;
		}
		set
		{
			collectableMinScore = Math.Max(0, Math.Min(1000, value));
		}
	}

	public bool ChooseBestActionsAutomatically { get; set; }

	public bool SpendGPOnBestNodesOnly { get; set; }

	public GatheringActionsRec GatherableActions { get; init; } = new GatheringActionsRec();

	public CollectableActionsRec CollectableActions { get; init; } = new CollectableActionsRec();

	public ConsumablesRec Consumables { get; init; } = new ConsumablesRec();

	public const int MaxCollectability = 1000;

	public const int MaxIntegrity = 10;

	public const int MaxLevel = 100;

	public const int MaxGvl = 1000;

	public const int MaxGP = 2000;

	private int gatherableMinGP;

	private int collectableMinGP;

	private int collectableActionsMinGP;

	private int collectableTagetScore = 1000;

	private int collectableMinScore = 400;

	public ConfigPreset(ConfigPreset original)
	{
		Enabled = original.Enabled;
		Name = original.Name;
		ItemLevel = original.ItemLevel._003CClone_003E_0024();
		ItemType = original.ItemType._003CClone_003E_0024();
		NodeType = original.NodeType._003CClone_003E_0024();
		UseGivingLandOnCooldown = original.UseGivingLandOnCooldown;
		GatherableMinGP = original.GatherableMinGP;
		CollectableMinGP = original.CollectableMinGP;
		CollectableActionsMinGP = original.CollectableActionsMinGP;
		CollectableAlwaysUseSolidAge = original.CollectableAlwaysUseSolidAge;
		CollectableTagetScore = original.CollectableTagetScore;
		CollectableMinScore = original.CollectableMinScore;
		ChooseBestActionsAutomatically = original.ChooseBestActionsAutomatically;
		SpendGPOnBestNodesOnly = original.SpendGPOnBestNodesOnly;
		GatherableActions = original.GatherableActions._003CClone_003E_0024();
		CollectableActions = original.CollectableActions._003CClone_003E_0024();
		Consumables = original.Consumables._003CClone_003E_0024();
	}

	public ConfigPreset MakeDefault()
	{
		return this with
		{
			Enabled = true,
			Name = "Default",
			ItemLevel = new LevelRec(),
			ItemType = new ItemTypeRec(),
			NodeType = new NodeTypeRec()
		};
	}

	public bool Match(IGatherable item)
	{
		//IL_006e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0073: Unknown result type (might be due to invalid IL or missing references)
		//IL_0076: Unknown result type (might be due to invalid IL or missing references)
		//IL_007b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0093: Unknown result type (might be due to invalid IL or missing references)
		//IL_0098: Unknown result type (might be due to invalid IL or missing references)
		//IL_009b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_014c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0151: Unknown result type (might be due to invalid IL or missing references)
		//IL_0172: Unknown result type (might be due to invalid IL or missing references)
		//IL_0177: Unknown result type (might be due to invalid IL or missing references)
		if (!Enabled)
		{
			return false;
		}
		if (item is Fish && ItemType.Fish)
		{
			return true;
		}
		if (!(item is Gatherable gatherable))
		{
			return false;
		}
		if (ItemLevel.UseGlv || gatherable.Level < ItemLevel.Min || gatherable.Level > ItemLevel.Max)
		{
			if (ItemLevel.UseGlv)
			{
				GatheringItem gatheringData = gatherable.GatheringData;
				if (((GatheringItem)(ref gatheringData)).GatheringItemLevel.RowId >= ItemLevel.Min)
				{
					gatheringData = gatherable.GatheringData;
					if (((GatheringItem)(ref gatheringData)).GatheringItemLevel.RowId <= ItemLevel.Max)
					{
						goto IL_00c4;
					}
				}
			}
			return false;
		}
		goto IL_00c4;
		IL_00c4:
		if (gatherable.NodeType switch
		{
			global::GatherBuddy.Enums.NodeType.Regular => NodeType.Regular ? 1 : 0, 
			global::GatherBuddy.Enums.NodeType.Unspoiled => NodeType.Unspoiled ? 1 : 0, 
			global::GatherBuddy.Enums.NodeType.Legendary => NodeType.Legendary ? 1 : 0, 
			global::GatherBuddy.Enums.NodeType.Ephemeral => NodeType.Ephemeral ? 1 : 0, 
			global::GatherBuddy.Enums.NodeType.Clouded => NodeType.Clouded ? 1 : 0, 
			_ => 0, 
		} == 0)
		{
			return false;
		}
		if (!gatherable.IsCrystal || !ItemType.Crystals)
		{
			Item itemData = gatherable.ItemData;
			if (!((Item)(ref itemData)).IsCollectable || !ItemType.Collectables)
			{
				if (!gatherable.IsCrystal)
				{
					itemData = gatherable.ItemData;
					if (!((Item)(ref itemData)).IsCollectable)
					{
						return ItemType.Other;
					}
				}
				return false;
			}
		}
		return true;
	}

	public string ToBase64String()
	{
		string s = JsonConvert.SerializeObject((object)this);
		return Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
	}

	public static ConfigPreset? FromBase64String(string base64String)
	{
		try
		{
			byte[] bytes = Convert.FromBase64String(base64String);
			return JsonConvert.DeserializeObject<ConfigPreset>(Encoding.UTF8.GetString(bytes));
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(37, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Failed to deserialize config preset: ");
				builder.AppendFormatted(t);
			}
			log.Debug(builder);
			return null;
		}
	}

	[CompilerGenerated]
	protected virtual bool PrintMembers(StringBuilder builder)
	{
		RuntimeHelpers.EnsureSufficientExecutionStack();
		builder.Append("Enabled = ");
		builder.Append(Enabled.ToString());
		builder.Append(", Name = ");
		builder.Append((object?)Name);
		builder.Append(", NodeType = ");
		builder.Append(NodeType);
		builder.Append(", ItemLevel = ");
		builder.Append(ItemLevel);
		builder.Append(", ItemType = ");
		builder.Append(ItemType);
		builder.Append(", UseGivingLandOnCooldown = ");
		builder.Append(UseGivingLandOnCooldown.ToString());
		builder.Append(", GatherableMinGP = ");
		builder.Append(GatherableMinGP.ToString());
		builder.Append(", CollectableMinGP = ");
		builder.Append(CollectableMinGP.ToString());
		builder.Append(", CollectableActionsMinGP = ");
		builder.Append(CollectableActionsMinGP.ToString());
		builder.Append(", CollectableAlwaysUseSolidAge = ");
		builder.Append(CollectableAlwaysUseSolidAge.ToString());
		builder.Append(", CollectableManualScores = ");
		builder.Append(CollectableManualScores.ToString());
		builder.Append(", CollectableTagetScore = ");
		builder.Append(CollectableTagetScore.ToString());
		builder.Append(", CollectableMinScore = ");
		builder.Append(CollectableMinScore.ToString());
		builder.Append(", ChooseBestActionsAutomatically = ");
		builder.Append(ChooseBestActionsAutomatically.ToString());
		builder.Append(", SpendGPOnBestNodesOnly = ");
		builder.Append(SpendGPOnBestNodesOnly.ToString());
		builder.Append(", GatherableActions = ");
		builder.Append(GatherableActions);
		builder.Append(", CollectableActions = ");
		builder.Append(CollectableActions);
		builder.Append(", Consumables = ");
		builder.Append(Consumables);
		return true;
	}

	[CompilerGenerated]
	public override int GetHashCode()
	{
		return (((((((((((((((((EqualityComparer<Type>.Default.GetHashCode(EqualityContract) * -1521134295 + EqualityComparer<int>.Default.GetHashCode(gatherableMinGP)) * -1521134295 + EqualityComparer<int>.Default.GetHashCode(collectableMinGP)) * -1521134295 + EqualityComparer<int>.Default.GetHashCode(collectableActionsMinGP)) * -1521134295 + EqualityComparer<int>.Default.GetHashCode(collectableTagetScore)) * -1521134295 + EqualityComparer<int>.Default.GetHashCode(collectableMinScore)) * -1521134295 + EqualityComparer<bool>.Default.GetHashCode(Enabled)) * -1521134295 + EqualityComparer<string>.Default.GetHashCode(Name)) * -1521134295 + EqualityComparer<NodeTypeRec>.Default.GetHashCode(NodeType)) * -1521134295 + EqualityComparer<LevelRec>.Default.GetHashCode(ItemLevel)) * -1521134295 + EqualityComparer<ItemTypeRec>.Default.GetHashCode(ItemType)) * -1521134295 + EqualityComparer<bool>.Default.GetHashCode(UseGivingLandOnCooldown)) * -1521134295 + EqualityComparer<bool>.Default.GetHashCode(CollectableAlwaysUseSolidAge)) * -1521134295 + EqualityComparer<bool>.Default.GetHashCode(CollectableManualScores)) * -1521134295 + EqualityComparer<bool>.Default.GetHashCode(ChooseBestActionsAutomatically)) * -1521134295 + EqualityComparer<bool>.Default.GetHashCode(SpendGPOnBestNodesOnly)) * -1521134295 + EqualityComparer<GatheringActionsRec>.Default.GetHashCode(GatherableActions)) * -1521134295 + EqualityComparer<CollectableActionsRec>.Default.GetHashCode(CollectableActions)) * -1521134295 + EqualityComparer<ConsumablesRec>.Default.GetHashCode(Consumables);
	}

	[CompilerGenerated]
	public virtual bool Equals(ConfigPreset? other)
	{
		if ((object)this != other)
		{
			if ((object)other != null && EqualityContract == other.EqualityContract && EqualityComparer<int>.Default.Equals(gatherableMinGP, other.gatherableMinGP) && EqualityComparer<int>.Default.Equals(collectableMinGP, other.collectableMinGP) && EqualityComparer<int>.Default.Equals(collectableActionsMinGP, other.collectableActionsMinGP) && EqualityComparer<int>.Default.Equals(collectableTagetScore, other.collectableTagetScore) && EqualityComparer<int>.Default.Equals(collectableMinScore, other.collectableMinScore) && EqualityComparer<bool>.Default.Equals(Enabled, other.Enabled) && EqualityComparer<string>.Default.Equals(Name, other.Name) && EqualityComparer<NodeTypeRec>.Default.Equals(NodeType, other.NodeType) && EqualityComparer<LevelRec>.Default.Equals(ItemLevel, other.ItemLevel) && EqualityComparer<ItemTypeRec>.Default.Equals(ItemType, other.ItemType) && EqualityComparer<bool>.Default.Equals(UseGivingLandOnCooldown, other.UseGivingLandOnCooldown) && EqualityComparer<bool>.Default.Equals(CollectableAlwaysUseSolidAge, other.CollectableAlwaysUseSolidAge) && EqualityComparer<bool>.Default.Equals(CollectableManualScores, other.CollectableManualScores) && EqualityComparer<bool>.Default.Equals(ChooseBestActionsAutomatically, other.ChooseBestActionsAutomatically) && EqualityComparer<bool>.Default.Equals(SpendGPOnBestNodesOnly, other.SpendGPOnBestNodesOnly) && EqualityComparer<GatheringActionsRec>.Default.Equals(GatherableActions, other.GatherableActions) && EqualityComparer<CollectableActionsRec>.Default.Equals(CollectableActions, other.CollectableActions))
			{
				return EqualityComparer<ConsumablesRec>.Default.Equals(Consumables, other.Consumables);
			}
			return false;
		}
		return true;
	}

	public ConfigPreset()
	{
	}
}
