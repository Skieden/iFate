using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Game;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Statuses;
using Dalamud.Plugin.Services;
using ElliLib.Extensions;
using ElliLib.Log;
using GatherBuddy.Classes;
using GatherBuddy.CustomInfo;
using GatherBuddy.Enums;
using GatherBuddy.Helpers;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace GatherBuddy.AutoGather.Helpers;

internal sealed class Diadem : IDisposable
{
	private const uint FirstNode = 33644u;

	private const uint LastNode = 33835u;

	private const uint TotalPaths = 4u;

	private const uint PathsPerJob = 2u;

	private const uint ChainsPerPath = 6u;

	private const uint NodesPerChain = 8u;

	private const uint NodesPerPath = 48u;

	private uint _lastNode;

	private readonly byte[] _indexes = new byte[4];

	private int _initialized;

	public static Territory Territory { get; }

	public static bool IsInside => Dalamud.ClientState.TerritoryType == 939;

	public static FrozenDictionary<GatheringType, ImmutableArray<uint>> ShortestPaths { get; }

	public static FrozenSet<GatheringNode> RegularBaseNodes { get; }

	public static FrozenSet<Gatherable> RegularItems { get; }

	public static FrozenSet<Gatherable> OddlyDelicateItems { get; }

	public static FrozenDictionary<uint, uint> RawToApprovedItemIds { get; }

	public static FrozenDictionary<uint, uint> ApprovedToRawItemIds { get; }

	public static ImmutableArray<(Vector3 From, Vector3 To)> Windmires { get; }

	static Diadem()
	{
		Territory = GatherBuddy.GameData.Territories[939u];
		Windmires = ImmutableCollectionsMarshal.AsImmutableArray(new(Vector3, Vector3)[18]
		{
			(Vector3.Create(-724.649f, 270.846f, -27.428f), Vector3.Create(-540.327f, 317.677f, 323.471f)),
			(Vector3.Create(-558.688f, 318.068f, 308.976f), Vector3.Create(-723.915f, 271.008f, -49.867f)),
			(Vector3.Create(-287.557f, 318.234f, 558.728f), Vector3.Create(-118.239f, 114.119f, 537.373f)),
			(Vector3.Create(-140.415f, 113.127f, 519.463f), Vector3.Create(-311.086f, 317.677f, 560.815f)),
			(Vector3.Create(274.797f, 85.048f, 470.526f), Vector3.Create(359.416f, -4.959f, 450.553f)),
			(Vector3.Create(467.156f, -25.674f, 187.769f), Vector3.Create(661.631f, 223.636f, -57.878f)),
			(Vector3.Create(713.13f, 218.108f, -334.355f), Vector3.Create(640.518f, 251.972f, -401.531f)),
			(Vector3.Create(603.883f, 251.803f, -411.563f), Vector3.Create(546.746f, 192.386f, -516.838f)),
			(Vector3.Create(469.004f, 191.349f, -667.111f), Vector3.Create(388.159f, 290.028f, -713.512f)),
			(Vector3.Create(177.985f, 292.541f, -737.72f), Vector3.Create(129.32f, -49.587f, -512.261f)),
			(Vector3.Create(-590.303f, 33.309f, -230.903f), Vector3.Create(-623.508f, 282.778f, -175.324f)),
			(Vector3.Create(-629.557f, 280.432f, -187.958f), Vector3.Create(-575.189f, 34.246f, -236.601f)),
			(Vector3.Create(340f, -4.986f, 471.19f), Vector3.Create(257.618f, 86.381f, 487.877f)),
			(Vector3.Create(137.765f, -50.296f, -481.785f), Vector3.Create(203.764f, 293.528f, -736.416f)),
			(Vector3.Create(434.434f, 289.603f, -735.568f), Vector3.Create(473.259f, 200.712f, -636.561f)),
			(Vector3.Create(528.247f, 189.653f, -494.262f), Vector3.Create(624.109f, 251.972f, -423.27f)),
			(Vector3.Create(636.711f, 251.792f, -389.12f), Vector3.Create(713.73f, 219.938f, -311.411f)),
			(Vector3.Create(657.981f, 222.43f, -33.609f), Vector3.Create(466.911f, -23.926f, 202.93f))
		});
		Dictionary<(Vector3, uint, uint), (float, ImmutableArray<byte>)> dictionary = new Dictionary<(Vector3, uint, uint), (float, ImmutableArray<byte>)>(4608);
		ImmutableArray<uint>.Builder builder = ImmutableArray.CreateBuilder<uint>(96);
		ImmutableArray<uint>[] array = new ImmutableArray<uint>[2];
		for (uint num = 0u; num < 2; num++)
		{
			dictionary.Clear();
			builder.Capacity = 96;
			ImmutableArray<byte> item = FindShortestPath(dictionary, GetNodePosition(num, 0u, 0u), num, 1u, 0u).Item2;
			uint num2 = 0u;
			uint num3 = 0u;
			builder.Add(33644 + num * 2 * 48 + num2++);
			for (int num4 = item.Length - 1; num4 >= 0; num4--)
			{
				builder.Add(33644 + (num * 2 + item[num4]) * 48 + ((item[num4] == 0) ? num2++ : num3++));
			}
			array[num] = builder.MoveToImmutable();
		}
		ShortestPaths = new Dictionary<GatheringType, ImmutableArray<uint>>
		{
			[GatheringType.Miner] = array[0],
			[GatheringType.Botanist] = array[1]
		}.ToFrozenDictionary();
		RegularBaseNodes = GatherBuddy.GameData.GatheringNodes.Values.Where((GatheringNode n) => n.WorldPositions.Keys.Any((uint nodeId) => nodeId >= 33644 && nodeId <= 33835)).ToFrozenSet();
		RegularItems = RegularBaseNodes.SelectMany((GatheringNode bn) => bn.Items).ToFrozenSet();
		global::_003C_003Ey__InlineArray2<Gatherable> buffer = default(global::_003C_003Ey__InlineArray2<Gatherable>);
		global::_003CPrivateImplementationDetails_003E.InlineArrayElementRef<global::_003C_003Ey__InlineArray2<Gatherable>, Gatherable>(ref buffer, 0) = GatherBuddy.GameData.Gatherables[31767u];
		global::_003CPrivateImplementationDetails_003E.InlineArrayElementRef<global::_003C_003Ey__InlineArray2<Gatherable>, Gatherable>(ref buffer, 1) = GatherBuddy.GameData.Gatherables[31769u];
		OddlyDelicateItems = FrozenSet.Create(global::_003CPrivateImplementationDetails_003E.InlineArrayAsReadOnlySpan<global::_003C_003Ey__InlineArray2<Gatherable>, Gatherable>(in buffer, 2));
		RawToApprovedItemIds = (from x in ((IEnumerable<HWDGathererInspection>)Dalamud.GameData.GetExcelSheet<HWDGathererInspection>((ClientLanguage?)null, (string)null)).SelectMany((HWDGathererInspection x) => (IEnumerable<HWDGathererInspectionDataStruct>)(object)((HWDGathererInspection)(ref x)).HWDGathererInspectionData)
			where ((HWDGathererInspectionDataStruct)(ref x)).RequiredItem.IsValid && ((HWDGathererInspectionDataStruct)(ref x)).RequiredItem.RowId != 0 && ((HWDGathererInspectionDataStruct)(ref x)).ItemReceived.IsValid && ((HWDGathererInspectionDataStruct)(ref x)).ItemReceived.RowId != 0
			select x).Where(delegate(HWDGathererInspectionDataStruct x)
		{
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Unknown result type (might be due to invalid IL or missing references)
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_000f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0012: Unknown result type (might be due to invalid IL or missing references)
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			//IL_0023: Unknown result type (might be due to invalid IL or missing references)
			//IL_0028: Unknown result type (might be due to invalid IL or missing references)
			//IL_002b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0030: Unknown result type (might be due to invalid IL or missing references)
			//IL_0033: Unknown result type (might be due to invalid IL or missing references)
			//IL_0038: Unknown result type (might be due to invalid IL or missing references)
			GatheringItem value = ((HWDGathererInspectionDataStruct)(ref x)).RequiredItem.Value;
			RowRef item2 = ((GatheringItem)(ref value)).Item;
			if (((RowRef)(ref item2)).Is<Item>())
			{
				value = ((HWDGathererInspectionDataStruct)(ref x)).RequiredItem.Value;
				item2 = ((GatheringItem)(ref value)).Item;
				return ((RowRef)(ref item2)).RowId != 0;
			}
			return false;
		}).ToFrozenDictionary(delegate(HWDGathererInspectionDataStruct x)
		{
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Unknown result type (might be due to invalid IL or missing references)
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_000f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0012: Unknown result type (might be due to invalid IL or missing references)
			//IL_0017: Unknown result type (might be due to invalid IL or missing references)
			GatheringItem value = ((HWDGathererInspectionDataStruct)(ref x)).RequiredItem.Value;
			RowRef item2 = ((GatheringItem)(ref value)).Item;
			return ((RowRef)(ref item2)).RowId;
		}, (HWDGathererInspectionDataStruct x) => ((HWDGathererInspectionDataStruct)(ref x)).ItemReceived.RowId);
		ApprovedToRawItemIds = RawToApprovedItemIds.ToFrozenDictionary((KeyValuePair<uint, uint> x) => x.Value, (KeyValuePair<uint, uint> x) => x.Key);
	}

	public Diadem()
	{
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Expected O, but got Unknown
		Dalamud.Framework.Update += new OnUpdateDelegate(OnUpdate);
	}

	public void Dispose()
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Expected O, but got Unknown
		Dalamud.Framework.Update -= new OnUpdateDelegate(OnUpdate);
	}

	public bool IsNodeAvailable(uint nodeId)
	{
		if (nodeId < 33644 || nodeId > 33835)
		{
			throw new ArgumentOutOfRangeException("nodeId");
		}
		uint num = nodeId - 33644;
		uint num2 = num / 48;
		uint num3 = num % 8;
		return _indexes[num2] == num3;
	}

	private static (float, ImmutableArray<byte>) FindShortestPath(Dictionary<(Vector3, uint, uint), (float, ImmutableArray<byte>)> cache, Vector3 pos, uint job, uint path0, uint path1)
	{
		if (path0 == 48 && path1 == 48)
		{
			return (Vector3.Distance(pos, GetNodePosition(job, 0u, 0u)), ImmutableArray<byte>.Empty);
		}
		(Vector3, uint, uint) key = (pos, path0, path1);
		if (cache.TryGetValue(key, out var value))
		{
			return value;
		}
		float num = float.PositiveInfinity;
		float num2 = float.PositiveInfinity;
		ImmutableArray<byte> immutableArray = default(ImmutableArray<byte>);
		ImmutableArray<byte> immutableArray2 = default(ImmutableArray<byte>);
		if (path0 < 48)
		{
			Vector3 nodePosition = GetNodePosition(job, 0u, path0);
			(float, ImmutableArray<byte>) tuple = FindShortestPath(cache, nodePosition, job, path0 + 1, path1);
			num = tuple.Item1;
			immutableArray = tuple.Item2;
			num += Vector3.Distance(pos, nodePosition);
		}
		if (path1 < 48)
		{
			Vector3 nodePosition2 = GetNodePosition(job, 1u, path1);
			(float, ImmutableArray<byte>) tuple2 = FindShortestPath(cache, nodePosition2, job, path0, path1 + 1);
			num2 = tuple2.Item1;
			immutableArray2 = tuple2.Item2;
			num2 += Vector3.Distance(pos, nodePosition2);
		}
		return cache[key] = ((!(num < num2)) ? (num2, immutableArray2.Add(1)) : (num, immutableArray.Add(0)));
	}

	private static Vector3 GetNodePosition(uint job, uint path, uint node)
	{
		uint key = 33644 + (job * 2 + path) * 48 + node;
		return WorldData.WorldLocationsByNodeId[key].Average();
	}

	private void OnUpdate(IFramework _)
	{
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Invalid comparison between Unknown and I4
		if (!IsInside)
		{
			Array.Fill(_indexes, (byte)0);
			_initialized = 15;
			return;
		}
		bool flag = Dalamud.Conditions[(ConditionFlag)6];
		if (flag)
		{
			IGameObject target = Dalamud.Targets.Target;
			if (target != null && (int)target.ObjectKind == 6)
			{
				uint baseId = target.BaseId;
				if (baseId >= 33644 && baseId <= 33835)
				{
					_lastNode = baseId;
				}
			}
		}
		else if (!flag && _lastNode != 0)
		{
			if (!((IEnumerable<IGameObject>)Dalamud.Objects).Any((IGameObject obj) => (int)obj.ObjectKind == 6 && obj.IsTargetable && obj.BaseId == _lastNode))
			{
				uint num = (_lastNode - 33644) / 48;
				uint num2 = (_lastNode - 33644 + 1) % 8;
				_indexes[num] = (byte)num2;
				_initialized |= 1 << (int)num;
				_lastNode = 0u;
			}
		}
		else
		{
			if (flag || _initialized == 15)
			{
				return;
			}
			int num3 = Player.Job switch
			{
				16u => 0, 
				17u => 2, 
				_ => -1, 
			};
			if (num3 < 0)
			{
				return;
			}
			uint effectId = AutoGather.Actions.Prospect.EffectId;
			IReadOnlyCollection<IStatus> status = Player.Status;
			if (status == null || !status.Any((IStatus s) => s.StatusId == effectId))
			{
				return;
			}
			foreach (IGameObject item in ((IEnumerable<IGameObject>)Dalamud.Objects).Where((IGameObject obj) => (int)obj.ObjectKind == 6))
			{
				uint nodeId = item.BaseId;
				if (nodeId < 33644 || nodeId > 33835)
				{
					continue;
				}
				int num4 = (int)((nodeId - 33644) / 48);
				uint num5 = (nodeId - 33644) % 8;
				if ((_initialized & (1 << num4)) != 0)
				{
					continue;
				}
				bool isEnabled;
				if (item.IsTargetable)
				{
					if (_indexes[num4] != num5)
					{
						Logger log = GatherBuddy.Log;
						Logger logger = log;
						Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(39, 3, log, out isEnabled);
						if (isEnabled)
						{
							builder.AppendLiteral("[Diadem] Changing path ");
							builder.AppendFormatted(num4);
							builder.AppendLiteral(" index from ");
							builder.AppendFormatted(_indexes[num4]);
							builder.AppendLiteral(" to ");
							builder.AppendFormatted(num5);
						}
						logger.Debug(builder);
						_indexes[num4] = (byte)num5;
					}
					_initialized |= 1 << num4;
				}
				else if (_indexes[num4] == num5 && nodeId >= 33644 + (long)num3 * 48L && nodeId < 33644 + ((long)num3 + 2L) * 48 && GatherBuddy.GameData.WorldCoords[nodeId].All((Vector3 v) => v.DistanceToPlayer() < 50f) && !((IEnumerable<IGameObject>)Dalamud.Objects).Where((IGameObject obj) => (int)obj.ObjectKind == 6 && obj.BaseId == nodeId && obj.IsTargetable).Any())
				{
					Logger log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(79, 3, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("[Diadem] Node #");
						builder2.AppendFormatted(num5);
						builder2.AppendLiteral(" not visible on path ");
						builder2.AppendFormatted(num4);
						builder2.AppendLiteral("; incrementing the index to ");
						builder2.AppendFormatted((long)(_indexes[num4] + 1) % 8L);
						builder2.AppendLiteral(" as a fallback.");
					}
					logger2.Debug(builder2);
					_indexes[num4] = (byte)((uint)(_indexes[num4] + 1) % 8u);
				}
			}
		}
	}
}
