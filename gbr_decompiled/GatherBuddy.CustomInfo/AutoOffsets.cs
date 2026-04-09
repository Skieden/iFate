using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using ElliLib.Log;
using GatherBuddy.Utilities;

namespace GatherBuddy.CustomInfo;

internal static class AutoOffsets
{
	[StructLayout(LayoutKind.Sequential, Pack = 1)]
	private struct OffsetEntry
	{
		public uint NodeId;

		public Vector3 NodePosition;

		public Vector3 Offset;

		public uint Crc32;

		public const int Size = 32;

		public readonly uint ComputeCrc32()
		{
			ReadOnlySpan<uint> readOnlySpan = MemoryMarshal.Cast<byte, uint>(MemoryMarshal.AsBytes(new ReadOnlySpan<OffsetEntry>(in this)));
			uint num = uint.MaxValue;
			for (int i = 0; i < 7; i++)
			{
				num = BitOperations.Crc32C(num, readOnlySpan[i]);
			}
			return ~num;
		}
	}

	private record struct Node(uint Id, Vector3 Position);

	private const int MaxOffsetsPerNode = 100;

	private const int TargetOffsetsPerNode = 50;

	private static readonly string AutoOffsetsDbPath;

	private static readonly Dictionary<Node, Dictionary<Vector2, Vector3>> OffsetsDict;

	private static readonly object WriteLock;

	static AutoOffsets()
	{
		AutoOffsetsDbPath = Path.Combine(Dalamud.PluginInterface.ConfigDirectory.FullName, "auto_offsets.dat");
		OffsetsDict = new Dictionary<Node, Dictionary<Vector2, Vector3>>();
		WriteLock = new object();
		ReadOffsets();
	}

	private static void ReadOffsets()
	{
		try
		{
			using FileStream fileStream = new FileStream(AutoOffsetsDbPath, FileMode.Open, FileAccess.Read);
			Span<byte> span = stackalloc byte[32];
			while (fileStream.Read(span) == 32)
			{
				ref OffsetEntry reference = ref MemoryMarshal.AsRef<OffsetEntry>(span);
				if (reference.ComputeCrc32() != reference.Crc32)
				{
					continue;
				}
				Node node = new Node(reference.NodeId, reference.NodePosition);
				Vector3 offset = reference.Offset;
				if (CheckSeparation(in node, in offset))
				{
					if (OffsetsDict.TryGetValue(node, out Dictionary<Vector2, Vector3> value))
					{
						value[QuantizeVector(in offset)] = offset;
						continue;
					}
					OffsetsDict[node] = new Dictionary<Vector2, Vector3> { [QuantizeVector(in offset)] = offset };
				}
			}
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(28, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Error loading auto offsets: ");
				builder.AppendFormatted(ex.Message);
			}
			log.Error(builder);
		}
	}

	private static void WriteAllOffsetsBackground()
	{
		Task.Run(async delegate
		{
			await Task.Delay(1);
			lock (WriteLock)
			{
				WriteAllOffsets();
			}
		});
	}

	private static void AppendOffsetBackground(Node node, Vector3 offset)
	{
		Task.Run(async delegate
		{
			await Task.Delay(1);
			lock (WriteLock)
			{
				try
				{
					using FileStream fileStream = new FileStream(AutoOffsetsDbPath, FileMode.Append, FileAccess.Write, FileShare.Read);
					if (fileStream.Position % 32 != 0L)
					{
						GatherBuddy.Log.Warning("Auto offsets file is corrupted. Rewriting the entire file.");
						fileStream.Close();
						WriteAllOffsets();
					}
					else
					{
						WriteOffsetToFile(fileStream, in node, in offset);
					}
				}
				catch (Exception ex)
				{
					Logger log = GatherBuddy.Log;
					bool isEnabled;
					Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(35, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder.AppendLiteral("Error writing auto offset to file: ");
						builder.AppendFormatted(ex.Message);
					}
					log.Error(builder);
				}
			}
		});
	}

	private static void WriteAllOffsets()
	{
		try
		{
			string text = AutoOffsetsDbPath + ".tmp";
			using (FileStream fs = new FileStream(text, FileMode.Create, FileAccess.Write))
			{
				foreach (KeyValuePair<Node, Dictionary<Vector2, Vector3>> item in OffsetsDict)
				{
					var (node2, dictionary2) = (KeyValuePair<Node, Dictionary<Vector2, Vector3>>)(ref item);
					foreach (Vector3 value in dictionary2.Values)
					{
						WriteOffsetToFile(fs, in node2, value);
					}
				}
			}
			File.Move(text, AutoOffsetsDbPath, overwrite: true);
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(36, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Error writing auto offsets to file: ");
				builder.AppendFormatted(ex.Message);
			}
			log.Error(builder);
		}
	}

	private static void WriteOffsetToFile(FileStream fs, in Node node, in Vector3 offset)
	{
		OffsetEntry reference = new OffsetEntry
		{
			NodeId = node.Id,
			NodePosition = node.Position,
			Offset = offset
		};
		reference.Crc32 = reference.ComputeCrc32();
		ReadOnlySpan<byte> buffer = MemoryMarshal.AsBytes(new ReadOnlySpan<OffsetEntry>(in reference));
		fs.Write(buffer);
	}

	public static void AddOffset(uint nodeId, in Vector3 nodePosition, in Vector3 offset)
	{
		Node node = new Node(nodeId, nodePosition);
		if (!CheckSeparation(in node, in offset))
		{
			return;
		}
		bool isEnabled;
		if (!Monitor.TryEnter(WriteLock, 0))
		{
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.VerboseInterpolatedStringHandler builder = new Logger.VerboseInterpolatedStringHandler(67, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[AutoOffsets] Rejected offset for node ");
				builder.AppendFormatted(nodeId);
				builder.AppendLiteral(": background I/O in progress");
			}
			logger.Verbose(builder);
			return;
		}
		try
		{
			bool flag;
			if (OffsetsDict.TryGetValue(node, out Dictionary<Vector2, Vector3> value))
			{
				flag = value.TryAdd(QuantizeVector(in offset), offset);
			}
			else
			{
				value = new Dictionary<Vector2, Vector3> { [QuantizeVector(in offset)] = offset };
				OffsetsDict[node] = value;
				flag = true;
			}
			if (flag)
			{
				Logger log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.VerboseInterpolatedStringHandler builder2 = new Logger.VerboseInterpolatedStringHandler(69, 3, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("[AutoOffsets] Added new offset for node ");
					builder2.AppendFormatted(nodeId);
					builder2.AppendLiteral(", distance ");
					builder2.AppendFormatted(Vector2.Distance(node.Position.ToVector2(), offset.ToVector2()), "F2");
					builder2.AppendLiteral("y, total offsets: ");
					builder2.AppendFormatted(value.Count);
				}
				logger2.Verbose(builder2);
				if (value.Count > 100)
				{
					ThinCollection(node, value);
					WriteAllOffsetsBackground();
				}
				else
				{
					AppendOffsetBackground(node, offset);
				}
			}
		}
		finally
		{
			Monitor.Exit(WriteLock);
		}
	}

	public static bool TryGetRandomOffset(uint nodeId, in Vector3 nodePosition, in Vector3 player, out Vector3 offset)
	{
		Node key = new Node(nodeId, nodePosition);
		offset = default(Vector3);
		if (!OffsetsDict.TryGetValue(key, out Dictionary<Vector2, Vector3> value) || value.Count == 0)
		{
			return false;
		}
		Vector2 value2 = Vector2.Normalize(player.ToVector2() - nodePosition.ToVector2());
		int count = value.Count;
		Span<ulong> span = stackalloc ulong[(count + 64 - 1) / 64];
		int num = 0;
		int num2 = 0;
		foreach (Vector3 value4 in value.Values)
		{
			Vector2 value3 = Vector2.Normalize(value4.ToVector2() - nodePosition.ToVector2());
			if (Vector2.Dot(value2, value3) >= 0.5f)
			{
				span[num2 / 64] |= (ulong)(1L << num2 % 64);
				num++;
			}
			num2++;
		}
		int num3 = Random.Shared.Next((num > 0) ? num : count);
		if (num > 0)
		{
			for (num2 = 0; num2 <= num3; num2++)
			{
				if ((span[num2 / 64] & (ulong)(1L << num2 % 64)) == 0L)
				{
					num3++;
				}
			}
		}
		offset = value.Values.ElementAt(num3);
		return true;
	}

	public static int GetOffsetCount(uint nodeId, in Vector3 nodePosition)
	{
		Node key = new Node(nodeId, nodePosition);
		if (!OffsetsDict.TryGetValue(key, out Dictionary<Vector2, Vector3> value))
		{
			return 0;
		}
		return value.Count;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector2 QuantizeVector(in Vector3 v)
	{
		return new Vector2(MathF.Round(v.X / 0.1f) * 0.1f, MathF.Round(v.Z / 0.1f) * 0.1f);
	}

	private static bool CheckSeparation(in Node node, in Vector3 offset)
	{
		if (MathF.Abs(node.Position.Y - offset.Y) > 2.5f)
		{
			return false;
		}
		if (Vector2.DistanceSquared(node.Position.ToVector2(), offset.ToVector2()) > 9f)
		{
			return false;
		}
		return true;
	}

	private static void ThinCollection(Node node, Dictionary<Vector2, Vector3> offsets)
	{
		Vector3[] array = offsets.Values.ToArray();
		int num = array.Length;
		Stopwatch stopwatch = Stopwatch.StartNew();
		ulong[] array2 = new ulong[(num + 63) / 64];
		(int, float)[] array3 = new(int, float)[num];
		for (int i = 0; i < num; i++)
		{
			array3[i] = FindNearest(array, array2, i);
		}
		PriorityQueue<int, float> priorityQueue = new PriorityQueue<int, float>(num);
		for (int j = 0; j < num; j++)
		{
			priorityQueue.Enqueue(j, array3[j].Item2);
		}
		int num2 = num;
		int element;
		float priority;
		while (num2 > 50 && priorityQueue.TryDequeue(out element, out priority))
		{
			if ((array2[element / 64] & (ulong)(1L << element % 64)) != 0L || priority != array3[element].Item2)
			{
				continue;
			}
			array2[element / 64] |= (ulong)(1L << element % 64);
			num2--;
			for (int k = 0; k < num; k++)
			{
				if ((array2[k / 64] & (ulong)(1L << k % 64)) == 0L && array3[k].Item1 == element)
				{
					array3[k] = FindNearest(array, array2, k);
					priorityQueue.Enqueue(k, array3[k].Item2);
				}
			}
		}
		for (int l = 0; l < num; l++)
		{
			if ((array2[l / 64] & (ulong)(1L << l % 64)) != 0L)
			{
				offsets.Remove(QuantizeVector(in array[l]));
			}
		}
		offsets.TrimExcess();
		stopwatch.Stop();
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(62, 4, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("[AutoOffsets] Thinned node ");
			builder.AppendFormatted(node.Id);
			builder.AppendLiteral(" collection from ");
			builder.AppendFormatted(num);
			builder.AppendLiteral(" to ");
			builder.AppendFormatted(offsets.Count);
			builder.AppendLiteral(" offsets in ");
			builder.AppendFormatted(stopwatch.Elapsed.TotalMilliseconds, "F3");
			builder.AppendLiteral("ms");
		}
		log.Debug(builder);
		static (int idx, float dist) FindNearest(Vector3[] points, ulong[] mask, int pointIdx)
		{
			int item = -1;
			float num3 = float.MaxValue;
			Vector2 value = points[pointIdx].ToVector2();
			for (int m = 0; m < points.Length; m++)
			{
				if (m != pointIdx && (mask[m / 64] & (ulong)(1L << m % 64)) == 0L)
				{
					float num4 = Vector2.DistanceSquared(value, points[m].ToVector2());
					if (num4 < num3)
					{
						num3 = num4;
						item = m;
					}
				}
			}
			return (idx: item, dist: num3);
		}
	}
}
