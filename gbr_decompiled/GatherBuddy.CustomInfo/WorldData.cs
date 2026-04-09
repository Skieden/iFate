using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using ElliLib.Log;
using GatherBuddy.Classes;
using Newtonsoft.Json;

namespace GatherBuddy.CustomInfo;

public static class WorldData
{
	private static string WorldLocationsPath;

	private static string NodeOffsetsPath;

	public static Dictionary<uint, List<Vector3>> WorldLocationsByNodeId { get; set; }

	public static Dictionary<Vector3, Vector3> NodeOffsets { get; set; }

	public static ReadOnlyCollection<(ushort BaseGathering, ushort BasePerception)> IlvConvertTable { get; private set; }

	public static event Action? WorldLocationsChanged;

	static WorldData()
	{
		WorldLocationsPath = Path.Combine(Dalamud.PluginInterface.ConfigDirectory.FullName, "world_locations.json");
		NodeOffsetsPath = Path.Combine(Dalamud.PluginInterface.ConfigDirectory.FullName, "node_offsets.json");
		WorldLocationsByNodeId = new Dictionary<uint, List<Vector3>>();
		NodeOffsets = new Dictionary<Vector3, Vector3>();
		LoadLocationsFromFile();
		LoadOffsetsFromFile();
		LoadIlvConvertTableFromFile();
	}

	private static void LoadOffsetsFromFile()
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Expected O, but got Unknown
		JsonSerializerSettings settings = new JsonSerializerSettings();
		string resourceName = "GatherBuddy.CustomInfo.node_offsets.json";
		NodeOffsets = (from x in LoadFromFile<List<OffsetPair>>(NodeOffsetsPath, resourceName, settings)
			group x by x.Original).ToDictionary((IGrouping<Vector3, OffsetPair> x) => x.Key, (IGrouping<Vector3, OffsetPair> x) => x.First().Offset);
	}

	private static void LoadLocationsFromFile()
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Expected O, but got Unknown
		string resourceName = "GatherBuddy.CustomInfo.world_locations.json";
		WorldLocationsByNodeId = LoadFromFile<Dictionary<uint, List<Vector3>>>(WorldLocationsPath, resourceName, new JsonSerializerSettings());
	}

	private static T LoadFromFile<T>(string path, string resourceName, JsonSerializerSettings settings)
	{
		T val2;
		T val;
		using (Stream stream = typeof(GatherBuddy).Assembly.GetManifestResourceStream(resourceName))
		{
			if (stream == null)
			{
				throw new FileNotFoundException("Embedded resource not found.", resourceName);
			}
			using StreamReader streamReader = new StreamReader(stream);
			val = JsonConvert.DeserializeObject<T>(streamReader.ReadToEnd(), settings);
			if (val == null)
			{
				throw new InvalidDataException("Failed to deserialize embedded resource " + resourceName + ".");
			}
			val2 = val;
		}
		if (!File.Exists(path))
		{
			File.WriteAllText(path, JsonConvert.SerializeObject((object)val2, (Formatting)1, settings));
		}
		else
		{
			val = JsonConvert.DeserializeObject<T>(File.ReadAllText(path), settings);
			T val3 = ((val != null) ? val : Activator.CreateInstance<T>());
			if (val2 is Dictionary<uint, List<Vector3>> defaultData && val3 is Dictionary<uint, List<Vector3>> existingData)
			{
				File.WriteAllText(path, JsonConvert.SerializeObject((object)MergeData(defaultData, existingData), (Formatting)1, settings));
			}
			else if (val2 is List<OffsetPair> defaultData2 && val3 is List<OffsetPair> existingData2)
			{
				File.WriteAllText(path, JsonConvert.SerializeObject((object)MergeData(defaultData2, existingData2), (Formatting)1, settings));
			}
		}
		val = JsonConvert.DeserializeObject<T>(File.ReadAllText(path), settings);
		if (val == null)
		{
			return Activator.CreateInstance<T>();
		}
		return val;
	}

	private static Dictionary<uint, List<Vector3>> MergeData(Dictionary<uint, List<Vector3>> defaultData, Dictionary<uint, List<Vector3>> existingData)
	{
		foreach (KeyValuePair<uint, List<Vector3>> defaultDatum in defaultData)
		{
			if (existingData.TryGetValue(defaultDatum.Key, out List<Vector3> value))
			{
				foreach (Vector3 item in defaultDatum.Value)
				{
					if (!value.Contains(item))
					{
						value.Add(item);
					}
				}
			}
			else
			{
				existingData[defaultDatum.Key] = new List<Vector3>(defaultDatum.Value);
			}
		}
		return existingData;
	}

	private static List<OffsetPair> MergeData(List<OffsetPair> defaultData, List<OffsetPair> existingData)
	{
		return (from v in existingData.Concat(defaultData)
			group v by v.Original into v
			select v.First()).ToList();
	}

	public static void AddOffset(Vector3 original, Vector3 offset)
	{
		if (NodeOffsets.ContainsKey(original))
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(53, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendFormatted(original);
				builder.AppendLiteral(" already has an offset of ");
				builder.AppendFormatted(NodeOffsets[original]);
				builder.AppendLiteral(". Unable to add new offset.");
			}
			log.Error(builder);
		}
		else
		{
			NodeOffsets[original] = offset;
			Task.Run((Action)SaveOffsetsToFile);
		}
	}

	public static void SaveOffsetsToFile()
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Expected O, but got Unknown
		JsonSerializerSettings val = new JsonSerializerSettings();
		string contents = JsonConvert.SerializeObject((object)NodeOffsets.Select((KeyValuePair<Vector3, Vector3> x) => new OffsetPair(x.Key, x.Value)).ToList(), (Formatting)1, val);
		File.WriteAllText(NodeOffsetsPath, contents);
	}

	public static void AddLocation(uint nodeId, Vector3 location)
	{
		if (!WorldLocationsByNodeId.TryGetValue(nodeId, out List<Vector3> value))
		{
			lock (WorldLocationsByNodeId)
			{
				value = (WorldLocationsByNodeId[nodeId] = new List<Vector3>());
			}
			foreach (GatheringNode item in GatherBuddy.GameData.GatheringNodes.Values.Where((GatheringNode v) => v.WorldPositions.ContainsKey(nodeId)))
			{
				item.WorldPositions[nodeId] = value;
			}
		}
		if (value.Contains(location))
		{
			return;
		}
		lock (WorldLocationsByNodeId)
		{
			value.Add(location);
		}
		Task.Run(delegate
		{
			lock (WorldLocationsByNodeId)
			{
				SaveLocationsToFile();
			}
		});
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(24, 2, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("Added location ");
			builder.AppendFormatted(location);
			builder.AppendLiteral(" to node ");
			builder.AppendFormatted(nodeId);
		}
		log.Debug(builder);
		WorldData.WorldLocationsChanged?.Invoke();
	}

	public static void SaveLocationsToFile()
	{
		string contents = JsonConvert.SerializeObject((object)WorldLocationsByNodeId, (Formatting)1);
		File.WriteAllText(WorldLocationsPath, contents);
	}

	[MemberNotNull("IlvConvertTable")]
	private static void LoadIlvConvertTableFromFile()
	{
		string text = "GatherBuddy.CustomInfo.IlvConvertTable.csv";
		StreamReader streamReader = new StreamReader(typeof(GatherBuddy).Assembly.GetManifestResourceStream(text) ?? throw new FileNotFoundException("Embedded resource not found.", text));
		streamReader.ReadLine();
		List<(ushort, ushort)> list = new List<(ushort, ushort)>(1000);
		while (true)
		{
			string text2 = streamReader.ReadLine();
			if (text2 == null || text2.Length <= 5)
			{
				break;
			}
			Span<ushort> span = new Span<ushort>(text2.Split(',').Select(ushort.Parse).ToArray());
			while (list.Count < span[0] + 1)
			{
				list.Add((0, 0));
			}
			list[span[0]] = (span[1], span[2]);
		}
		int count = list.Count;
		List<(ushort, ushort)> list2 = new List<(ushort, ushort)>(count);
		CollectionsMarshal.SetCount(list2, count);
		Span<(ushort, ushort)> span2 = CollectionsMarshal.AsSpan(list2);
		int num = 0;
		foreach (var item in list)
		{
			span2[num] = item;
			num++;
		}
		IlvConvertTable = new ReadOnlyCollection<(ushort, ushort)>(list2);
	}
}
