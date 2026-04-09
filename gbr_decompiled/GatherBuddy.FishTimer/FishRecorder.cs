using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Statuses;
using Dalamud.Plugin.Services;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using GatherBuddy.Classes;
using GatherBuddy.Enums;
using GatherBuddy.FishTimer.Parser;
using GatherBuddy.Helpers;
using GatherBuddy.Models;
using GatherBuddy.Plugin;
using GatherBuddy.SeFunctions;
using GatherBuddy.Structs;
using GatherBuddy.Time;
using GatherBuddy.Utilities;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;
using MessagePack;
using Newtonsoft.Json;

namespace GatherBuddy.FishTimer;

public class FishRecorder : IDisposable
{
	private class Vector3Comparer : IEqualityComparer<Vector3>
	{
		public bool Equals(Vector3 x, Vector3 y)
		{
			return ArePositionsIdentical(x, y);
		}

		public int GetHashCode(Vector3 obj)
		{
			int value = (int)obj.X;
			int value2 = (int)obj.Y;
			int value3 = (int)obj.Z;
			return HashCode.Combine(value, value2, value3);
		}
	}

	[Flags]
	internal enum CatchSteps
	{
		None = 0,
		BeganFishing = 1,
		IdentifiedSpot = 2,
		FishBit = 4,
		FishCaught = 8,
		Mooch = 0x10,
		FishReeled = 0x20,
		NoMoreHook = 0x40
	}

	private class FishRecorderClient : HttpClient
	{
		internal FishRecorderClient()
			: base(new RateLimitingHandler(new HttpClientHandler()))
		{
			string text = typeof(GatherBuddy).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";
			base.DefaultRequestHeaders.Add("X-Client-Version", text);
			base.DefaultRequestHeaders.UserAgent.Clear();
			base.DefaultRequestHeaders.UserAgent.ParseAdd("GatherBuddyReborn/" + text + " (https://github.com/FFXIV-CombatReborn/GatherBuddyReborn)");
		}
	}

	private class RateLimitingHandler : DelegatingHandler
	{
		internal RateLimitingHandler(HttpMessageHandler innerHandler)
			: base(innerHandler)
		{
		}

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			HttpResponseMessage httpResponseMessage;
			while (true)
			{
				httpResponseMessage = await base.SendAsync(request, cancellationToken);
				if (httpResponseMessage.IsSuccessStatusCode)
				{
					return httpResponseMessage;
				}
				if (httpResponseMessage.StatusCode != HttpStatusCode.TooManyRequests)
				{
					break;
				}
				if (!httpResponseMessage.Headers.TryGetValues("X-Rate-Limit-Reset", out IEnumerable<string> values) || !int.TryParse(values.FirstOrDefault(), out var result))
				{
					await Task.Delay(TimeSpan.FromSeconds(10L), cancellationToken);
				}
				else
				{
					await Task.Delay(TimeSpan.FromSeconds(result), cancellationToken);
				}
			}
			httpResponseMessage.EnsureSuccessStatusCode();
			return httpResponseMessage;
		}
	}

	public readonly List<FishRecord> Records = new List<FishRecord>();

	public readonly Dictionary<uint, FishRecordTimes> Times = new Dictionary<uint, FishRecordTimes>();

	public const string FishRecordFileName = "fish_records.dat";

	public readonly DirectoryInfo FishRecordDirectory;

	public int Changes;

	public TimeStamp SaveTime = TimeStamp.MaxValue;

	public const int DeadLureTiming = 5000;

	public const int InvalidLureTiming = 5500;

	public readonly FishingParser Parser;

	internal CatchSteps Step;

	internal FishingState LastState;

	internal readonly Stopwatch Timer = new Stopwatch();

	internal readonly Stopwatch LureTimer = new Stopwatch();

	private byte _currentLureStack;

	public Fish? LastCatch;

	public FishRecord Record = new FishRecord();

	private static readonly uint GatheringIdx;

	private static readonly uint PerceptionIdx;

	public const string RemoteUrl = "https://sevxzz9056.execute-api.us-east-1.amazonaws.com/fishwrap";

	public const string RemoteFishRecordsFileName = "GatherBuddy.CustomInfo.fish_records.json";

	private const int RecordsPerRequest = 100;

	internal List<FishRecord> RemoteRecords = new List<FishRecord>();

	internal Queue<FishRecord> RecordsToUpload = new Queue<FishRecord>();

	public DateTime NextRemoteRecordsUpdate = DateTime.MinValue;

	private readonly Random _random = new Random(Guid.NewGuid().GetHashCode());

	public Task RemoteRecordsUploadTask { get; private set; } = Task.CompletedTask;

	private CancellationTokenSource RemoteRecordsCancellationTokenSource { get; } = new CancellationTokenSource();

	public bool UploadTaskReady => RemoteRecordsUploadTask.IsCompleted;

	public event Action UsedLure;

	public FishRecorder(IGameInteropProvider provider)
	{
		FishRecordDirectory = Dalamud.PluginInterface.ConfigDirectory;
		try
		{
			Directory.CreateDirectory(FishRecordDirectory.FullName);
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(41, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Could not create fish record directory ");
				builder.AppendFormatted(FishRecordDirectory.FullName);
				builder.AppendLiteral(":\n");
				builder.AppendFormatted(t);
			}
			log.Error(builder);
		}
		FileInfo file = new FileInfo(Path.Combine(FishRecordDirectory.FullName, "fish_records.dat"));
		LoadFile(file);
		LoadRemoteFile();
		if (Changes > 0)
		{
			WriteFile();
			ResetTimes();
		}
		Parser = new FishingParser(provider);
		SubscribeToParser();
		UsedLure += LureTimer.Restart;
	}

	public void Enable()
	{
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_0021: Expected O, but got Unknown
		Parser.Enable();
		Dalamud.Framework.Update += new OnUpdateDelegate(OnFrameworkUpdate);
	}

	public void Disable()
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Expected O, but got Unknown
		Dalamud.Framework.Update -= new OnUpdateDelegate(OnFrameworkUpdate);
		Parser.Disable();
	}

	public void Dispose()
	{
		Disable();
		Parser.Dispose();
		StopRemoteRecordsRequests();
		WriteRemoteFile();
		if (Changes > 0)
		{
			WriteFile();
		}
	}

	private void AddUnchecked(FishRecord record)
	{
		Records.Add(record);
		if (ShouldUploadRecord(record))
		{
			RecordsToUpload.Enqueue(record);
		}
		AddRecordToTimes(record);
		AddChanges();
	}

	internal bool AddChecked(FishRecord record)
	{
		if (!CheckSimilarity(record))
		{
			return false;
		}
		AddUnchecked(record);
		return true;
	}

	private void AddRecordToTimes(FishRecord record)
	{
		if (record.Catch != null && record.Flags.HasFlag(Effects.Valid) && (!record.Flags.HasLure() || record.Flags.HasValidLure()))
		{
			if (!Times.TryGetValue(record.Catch.ItemId, out FishRecordTimes value))
			{
				value = new FishRecordTimes();
				Times[record.Catch.ItemId] = value;
			}
			value.Apply(record.Bait.Id, record.Bite, record.Flags.HasFlag(Effects.Chum));
		}
	}

	public void Add(FishRecord record)
	{
		AddChecked(record);
		if (Changes > 20)
		{
			WriteFile();
		}
	}

	public void Remove(int idx)
	{
		FishRecord record = Records[idx];
		Records.RemoveAt(idx);
		RemoveRecordFromTimes(record);
		if (AddChanges() > 20)
		{
			WriteFile();
		}
	}

	private void RemoveRecordFromTimes(FishRecord record)
	{
		if (!record.Flags.HasFlag(Effects.Valid) || !record.HasCatch)
		{
			return;
		}
		if (!Times.TryGetValue(record.Catch.ItemId, out FishRecordTimes value) || !value.Data.TryGetValue(record.Bait.Id, out var value2))
		{
			GatherBuddy.Log.Error("Invalid state in fish records.");
		}
		else
		{
			if (value2.Max != record.Bite && value2.MaxChum != record.Bite && value2.Min != record.Bite && value2.MinChum != record.Bite)
			{
				return;
			}
			value.Data.Remove(record.Bait.Id);
			foreach (FishRecord item in Records.Where((FishRecord r) => r.Flags.HasFlag(Effects.Valid) && (!record.Flags.HasLure() || record.Flags.HasValidLure()) && r.Catch?.ItemId == record.Catch.ItemId && r.Bait.Id == record.Bait.Id))
			{
				value.Apply(item.Bait.Id, item.Bite, item.Flags.HasFlag(Effects.Chum));
			}
			if (value.Data.Count != 0)
			{
				if (value.All.Max == record.Bite)
				{
					value.All.Max = value.Data.Values.Max((FishRecordTimes.Times r) => r.Max);
				}
				if (value.All.MaxChum == record.Bite)
				{
					value.All.MaxChum = value.Data.Values.Max((FishRecordTimes.Times r) => r.MaxChum);
				}
				if (value.All.Min == record.Bite)
				{
					value.All.Min = value.Data.Values.Min((FishRecordTimes.Times r) => r.Min);
				}
				if (value.All.MinChum == record.Bite)
				{
					value.All.MinChum = value.Data.Values.Min((FishRecordTimes.Times r) => r.MinChum);
				}
			}
			else
			{
				value.All = default(FishRecordTimes.Times);
			}
		}
	}

	private void ResetTimes()
	{
		Times.Clear();
		foreach (FishRecord record in Records)
		{
			AddRecordToTimes(record);
		}
	}

	public void RemoveInvalid()
	{
		if (Records.RemoveAll((FishRecord r) => !r.Flags.HasFlag(Effects.Valid)) > 0)
		{
			ResetTimes();
			WriteFile();
		}
	}

	public void RemoveDuplicates()
	{
		int count = Records.Count;
		for (int i = 0; i < Records.Count; i++)
		{
			FishRecord lhs = Records[i];
			for (int num = Records.Count - 1; num > i; num--)
			{
				if (Similar(lhs, Records[num]))
				{
					Records.RemoveAt(num);
				}
			}
		}
		if (count != Records.Count)
		{
			ResetTimes();
			WriteFile();
		}
	}

	private static bool Similar(FishRecord lhs, FishRecord rhs)
	{
		if (!lhs.Flags.HasFlag(Effects.Legacy))
		{
			return Math.Abs(lhs.TimeStamp - rhs.TimeStamp) < 1000;
		}
		if (lhs.Flags == rhs.Flags && lhs.CatchId == rhs.CatchId)
		{
			return lhs.Bite == rhs.Bite;
		}
		return false;
	}

	private bool CheckSimilarity(FishRecord record)
	{
		return !Records.Any((FishRecord r) => Similar(r, record));
	}

	private bool ShouldUploadRecord(FishRecord record)
	{
		if (!record.PositionDataValid)
		{
			GatherBuddy.Log.Debug("[Upload Filter] Skipping upload - position data invalid");
			return false;
		}
		if (record.FishingSpot == null)
		{
			GatherBuddy.Log.Debug("[Upload Filter] Skipping upload - fishing spot is null");
			return false;
		}
		List<Vector3> list = (from r in RemoteRecords.Union(RecordsToUpload)
			where r.FishingSpot == record.FishingSpot && r.PositionDataValid
			select r.Position).Distinct(new Vector3Comparer()).ToList();
		Logger log = GatherBuddy.Log;
		Logger logger = log;
		bool isEnabled;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(53, 2, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("[Upload Filter] Fishing spot '");
			builder.AppendFormatted(record.FishingSpot.Name);
			builder.AppendLiteral("' has ");
			builder.AppendFormatted(list.Count);
			builder.AppendLiteral(" unique positions");
		}
		logger.Debug(builder);
		if (list.Count >= 50)
		{
			GatherBuddy.Log.Debug("[Upload Filter] Skipping upload - fishing spot already has 50+ positions");
			return false;
		}
		Vector3 recordPosition = record.Position;
		if (list.Any((Vector3 pos) => ArePositionsIdentical(pos, recordPosition)))
		{
			GatherBuddy.Log.Debug("[Upload Filter] Skipping upload - position already exists in database or upload queue");
			return false;
		}
		log = GatherBuddy.Log;
		Logger logger2 = log;
		Logger.InformationInterpolatedStringHandler builder2 = new Logger.InformationInterpolatedStringHandler(70, 4, log, out isEnabled);
		if (isEnabled)
		{
			builder2.AppendLiteral("[Upload Filter] Queuing record for upload - new position for '");
			builder2.AppendFormatted(record.FishingSpot.Name);
			builder2.AppendLiteral("' (");
			builder2.AppendFormatted(recordPosition.X, "F2");
			builder2.AppendLiteral(", ");
			builder2.AppendFormatted(recordPosition.Y, "F2");
			builder2.AppendLiteral(", ");
			builder2.AppendFormatted(recordPosition.Z, "F2");
			builder2.AppendLiteral(")");
		}
		logger2.Information(builder2);
		return true;
	}

	private static bool ArePositionsIdentical(Vector3 pos1, Vector3 pos2)
	{
		if (Math.Abs(pos1.X - pos2.X) < 1f && Math.Abs(pos1.Y - pos2.Y) < 1f)
		{
			return Math.Abs(pos1.Z - pos2.Z) < 1f;
		}
		return false;
	}

	public int AddChanges()
	{
		SaveTime = TimeStamp.UtcNow.AddMinutes(3L);
		return ++Changes;
	}

	public void WriteFile()
	{
		FileInfo file = new FileInfo(Path.Combine(FishRecordDirectory.FullName, "fish_records.dat"));
		Changes = 0;
		SaveTime = TimeStamp.MaxValue;
		WriteFileInternal(file, remote: false);
	}

	private void WriteFileInternal(FileInfo file, bool remote)
	{
		Logger log = GatherBuddy.Log;
		Logger logger = log;
		bool isEnabled;
		Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(42, 2, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("Saving fish record file to ");
			builder.AppendFormatted(file.FullName);
			builder.AppendLiteral(" with ");
			builder.AppendFormatted(Changes);
			builder.AppendLiteral(" changes.");
		}
		logger.Debug(builder);
		try
		{
			byte[] recordBytes = GetRecordBytes(remote);
			File.WriteAllBytes(file.FullName, recordBytes);
		}
		catch (Exception t)
		{
			log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(35, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("Could not write fish record file ");
				builder2.AppendFormatted(file.FullName);
				builder2.AppendLiteral(":\n");
				builder2.AppendFormatted(t);
			}
			logger2.Error(builder2);
		}
	}

	private void TimedSave()
	{
		if (TimeStamp.UtcNow > SaveTime)
		{
			WriteFile();
		}
	}

	public string ExportBase64()
	{
		return Functions.CompressedBase64(GetRecordBytes(remote: false));
	}

	public void ExportJson(FileInfo file)
	{
		bool isEnabled;
		try
		{
			string contents = JsonConvert.SerializeObject((object)Records.Select((FishRecord r) => r.ToJson()), (Formatting)1);
			File.WriteAllText(file.FullName, contents);
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(27, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Exported ");
				builder.AppendFormatted(Records.Count);
				builder.AppendLiteral(" fish records to ");
				builder.AppendFormatted(file.FullName);
				builder.AppendLiteral(".");
			}
			logger.Information(builder);
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.WarningInterpolatedStringHandler builder2 = new Logger.WarningInterpolatedStringHandler(32, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("Could not export json file to ");
				builder2.AppendFormatted(file.FullName);
				builder2.AppendLiteral(":\n");
				builder2.AppendFormatted(t);
			}
			logger2.Warning(builder2);
		}
	}

	public void ImportBase64(string data)
	{
		try
		{
			List<FishRecord> newRecords = ReadBytes(Functions.DecompressedBase64(data), "Imported Data");
			MergeRecordsIn(newRecords);
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.WarningInterpolatedStringHandler builder = new Logger.WarningInterpolatedStringHandler(36, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Error while importing fish records:\n");
				builder.AppendFormatted(t);
			}
			log.Warning(builder);
		}
	}

	public void MergeRecordsIn(IReadOnlyList<FishRecord> newRecords)
	{
		foreach (FishRecord item in newRecords.Where(CheckSimilarity))
		{
			AddUnchecked(item);
		}
		if (Changes > 0)
		{
			WriteFile();
		}
	}

	public static List<FishRecord> ReadFile(FileInfo file)
	{
		if (!file.Exists)
		{
			return new List<FishRecord>();
		}
		try
		{
			return ReadBytes(File.ReadAllBytes(file.FullName), "File " + file.FullName);
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(41, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Unknown error reading fish record file ");
				builder.AppendFormatted(file.FullName);
				builder.AppendLiteral(":\n");
				builder.AppendFormatted(t);
			}
			log.Error(builder);
			return new List<FishRecord>();
		}
	}

	private byte[] GetRecordBytes(bool remote)
	{
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.WriteByte(2);
		List<FishRecord> value = (remote ? RemoteRecords : Records);
		MessagePackSerializer.Serialize(memoryStream, value);
		return memoryStream.ToArray();
	}

	private static List<FishRecord> ReadBytes(byte[] data, string name)
	{
		if (data.Length == 0)
		{
			return new List<FishRecord>();
		}
		bool isEnabled;
		switch (data[0])
		{
		case 1:
		{
			if (data.Length % 32 != 1)
			{
				Logger log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(52, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendFormatted(name);
					builder2.AppendLiteral(" has no valid size for its record version, skipped.\n");
				}
				logger2.Error(builder2);
				return new List<FishRecord>();
			}
			int num = (data.Length - 1) / 32;
			List<FishRecord> list = new List<FishRecord>(num);
			for (int i = 0; i < num; i++)
			{
				if (!FishRecord.FromBytesV1(data, 1 + i * 32, out FishRecord record))
				{
					Logger log = GatherBuddy.Log;
					Logger logger3 = log;
					Logger.ErrorInterpolatedStringHandler builder3 = new Logger.ErrorInterpolatedStringHandler(34, 2, log, out isEnabled);
					if (isEnabled)
					{
						builder3.AppendFormatted(name);
						builder3.AppendLiteral("'s ");
						builder3.AppendFormatted(i);
						builder3.AppendLiteral("th record is invalid, skipped.\n");
					}
					logger3.Error(builder3);
				}
				else
				{
					list.Add(record);
				}
			}
			return list;
		}
		case 2:
		{
			Span<byte> span = data.AsSpan();
			Span<byte> span2 = span.Slice(1, span.Length - 1);
			try
			{
				return MessagePackSerializer.Deserialize<List<FishRecord>>(span2.ToArray());
			}
			catch (Exception)
			{
				Logger log = GatherBuddy.Log;
				Logger logger4 = log;
				Logger.ErrorInterpolatedStringHandler builder4 = new Logger.ErrorInterpolatedStringHandler(46, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder4.AppendFormatted(name);
					builder4.AppendLiteral(" was unable to be deserialized using V2 logic.");
				}
				logger4.Error(builder4);
				return new List<FishRecord>();
			}
		}
		default:
		{
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(39, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendFormatted(name);
				builder.AppendLiteral(" has no valid record version, skipped.\n");
			}
			logger.Error(builder);
			return new List<FishRecord>();
		}
		}
	}

	private void LoadFile(FileInfo file)
	{
		if (!file.Exists)
		{
			return;
		}
		try
		{
			Records.AddRange(ReadFile(file));
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(34, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Could not read fish record file ");
				builder.AppendFormatted(file.FullName);
				builder.AppendLiteral(":\n");
				builder.AppendFormatted(t);
			}
			log.Error(builder);
		}
		ResetTimes();
	}

	private static Bait GetCurrentBait()
	{
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		uint? currentSwimBait = GatherBuddy.EventFramework.CurrentSwimBait;
		bool isEnabled;
		Logger log;
		if (currentSwimBait.HasValue)
		{
			uint valueOrDefault = currentSwimBait.GetValueOrDefault();
			if (GatherBuddy.GameData.Fishes.TryGetValue(valueOrDefault, out Fish value))
			{
				return new Bait(value.ItemData);
			}
			log = GatherBuddy.Log;
			Logger logger = log;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(61, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Item with id ");
				builder.AppendFormatted(valueOrDefault);
				builder.AppendLiteral(" is not a known type of fish to be used as bait.");
			}
			logger.Error(builder);
			return Bait.Unknown;
		}
		uint current = GatherBuddy.CurrentBait.Current;
		if (GatherBuddy.GameData.Bait.TryGetValue(current, out Bait value2))
		{
			return value2;
		}
		log = GatherBuddy.Log;
		Logger logger2 = log;
		Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(42, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder2.AppendLiteral("Item with id ");
			builder2.AppendFormatted(current);
			builder2.AppendLiteral(" is not a known type of bait.");
		}
		logger2.Error(builder2);
		return Bait.Unknown;
	}

	private void CheckBuffs()
	{
		IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
		StatusList val = ((localPlayer != null) ? ((IBattleChara)localPlayer).StatusList : null);
		if (val == null)
		{
			return;
		}
		foreach (IStatus item in val)
		{
			FishRecord record;
			Effects flags = (record = Record).Flags;
			record.Flags = (Effects)((uint)flags | (uint)(item.StatusId switch
			{
				761u => 1, 
				763u => 2, 
				568u => 4, 
				762u => 8, 
				1804u => 16, 
				1803u => 32, 
				2780u => 64, 
				3907u => 131072, 
				850u => 128, 
				765u => 256, 
				_ => 0, 
			}));
		}
		if (Record.Flags.HasFlag(Effects.Patience) && Record.Flags.HasFlag(Effects.Patience2))
		{
			Record.Flags &= ~Effects.Patience;
		}
	}

	private void UpdateLure()
	{
		IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
		StatusList val = ((localPlayer != null) ? ((IBattleChara)localPlayer).StatusList : null);
		if (val == null)
		{
			return;
		}
		using (IEnumerator<IStatus> enumerator = val.GetEnumerator())
		{
			Effects flags;
			FishRecord record;
			Effects effects;
			for (; enumerator.MoveNext(); record.Flags = flags | effects)
			{
				IStatus current = enumerator.Current;
				flags = (record = Record).Flags;
				switch (current.StatusId)
				{
				case 3972u:
					if (current.Param == 1)
					{
						effects = Effects.AmbitiousLure1;
						continue;
					}
					if (current.Param == 2)
					{
						effects = Effects.AmbitiousLure2;
						continue;
					}
					if (current.Param == 3)
					{
						effects = Effects.AmbitiousLure1 | Effects.AmbitiousLure2;
						continue;
					}
					break;
				case 3973u:
					if (current.Param == 1)
					{
						effects = Effects.ModestLure1;
						continue;
					}
					if (current.Param == 2)
					{
						effects = Effects.ModestLure2;
						continue;
					}
					if (current.Param == 3)
					{
						effects = Effects.ModestLure1 | Effects.ModestLure2;
						continue;
					}
					break;
				}
				effects = Effects.None;
			}
		}
		if (Record.Flags.HasLure() && LureTimer.ElapsedMilliseconds >= 5500)
		{
			Record.Flags |= Effects.ValidLure;
		}
		LureTimer.Stop();
	}

	private static int GetContentHash(ulong id)
	{
		ulong num = ((id << 5) - id) & 0xFFFFFFFFu;
		ulong num2 = (id << 4) + id >> 32;
		return (int)((num & 0x45551555) | ((num2 ^ num) & 0x2AAA8AAA) | 0x10002000);
	}

	private unsafe void CheckStats()
	{
		UIState* ptr = UIState.Instance();
		if (ptr != null)
		{
			Record.Gathering = (ushort)((PlayerState)(&((UIState)ptr).PlayerState)).Attributes[(int)GatheringIdx];
			Record.Perception = (ushort)((PlayerState)(&((UIState)ptr).PlayerState)).Attributes[(int)PerceptionIdx];
		}
	}

	private void Reset()
	{
		LastCatch = Record.Catch ?? LastCatch;
		Record = new FishRecord
		{
			Flags = Effects.Valid
		};
		Step = CatchSteps.None;
		Record.TimeStamp = TimeStamp.Epoch;
		Timer.Reset();
		LureTimer.Reset();
		_currentLureStack = 0;
	}

	private void SubscribeToParser()
	{
		Parser.BeganFishing += OnBeganFishing;
		Parser.BeganMooching += OnMooch;
		Parser.CaughtFish += OnCatch;
		Parser.IdentifiedSpot += OnIdentification;
		Parser.HookedIn += OnHooking;
	}

	private void OnBeganFishing(FishingSpot? spot)
	{
		//IL_00b3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bf: Unknown result type (might be due to invalid IL or missing references)
		Reset();
		Record.TimeStamp = GatherBuddy.Time.ServerTime;
		Timer.Start();
		Step = CatchSteps.BeganFishing;
		CheckBuffs();
		CheckStats();
		Record.Bait = GetCurrentBait();
		Record.FishingSpot = spot;
		Record.Position = Player.Position;
		Record.RotationAngle = new Angle(Player.Rotation);
		string worldName = Player.CurrentWorld;
		if (worldName != null)
		{
			World world = ((IEnumerable<World>)Dalamud.GameData.GetExcelSheet<World>((ClientLanguage?)null, (string)null)).FirstOrDefault((Func<World, bool>)((World w) => ((object)((World)(ref w)).Name/*cast due to .constrained prefix*/).ToString().Equals(worldName, StringComparison.OrdinalIgnoreCase)));
			Record.World = world;
		}
		if (Record.HasSpot)
		{
			Step |= CatchSteps.IdentifiedSpot;
		}
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.VerboseInterpolatedStringHandler builder = new Logger.VerboseInterpolatedStringHandler(25, 2, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("Began fishing at ");
			builder.AppendFormatted(spot?.Name ?? "Undiscovered Fishing Hole");
			builder.AppendLiteral(" using ");
			builder.AppendFormatted(Record.Bait.Name);
			builder.AppendLiteral(".");
		}
		log.Verbose(builder);
	}

	private void OnBite()
	{
		Timer.Stop();
		UpdateLure();
		Record.SetTugHook(GatherBuddy.TugType.Bite, Record.Hook);
		Step |= CatchSteps.FishBit;
		bool isEnabled;
		if (LureTimer.ElapsedMilliseconds > 0)
		{
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.VerboseInterpolatedStringHandler builder = new Logger.VerboseInterpolatedStringHandler(52, 3, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Fish bit with ");
				builder.AppendFormatted(Record.Tug);
				builder.AppendLiteral(" after ");
				builder.AppendFormatted(Timer.ElapsedMilliseconds);
				builder.AppendLiteral(" ms. Time since last lure: ");
				builder.AppendFormatted(LureTimer.ElapsedMilliseconds);
				builder.AppendLiteral(" ms.");
			}
			logger.Verbose(builder);
		}
		else
		{
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.VerboseInterpolatedStringHandler builder2 = new Logger.VerboseInterpolatedStringHandler(25, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("Fish bit with ");
				builder2.AppendFormatted(Record.Tug);
				builder2.AppendLiteral(" after ");
				builder2.AppendFormatted(Timer.ElapsedMilliseconds);
				builder2.AppendLiteral(" ms.");
			}
			logger2.Verbose(builder2);
		}
	}

	private void OnIdentification(FishingSpot spot)
	{
		Record.FishingSpot = spot;
		Step |= CatchSteps.IdentifiedSpot;
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.VerboseInterpolatedStringHandler builder = new Logger.VerboseInterpolatedStringHandler(47, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("Identified previously unknown fishing spot as ");
			builder.AppendFormatted(spot.Name);
			builder.AppendLiteral(".");
		}
		log.Verbose(builder);
	}

	private void OnHooking(HookSet hook)
	{
		if (!Step.HasFlag(CatchSteps.FishReeled) && !Step.HasFlag(CatchSteps.NoMoreHook))
		{
			Record.SetTugHook(Record.Tug, hook);
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.VerboseInterpolatedStringHandler builder = new Logger.VerboseInterpolatedStringHandler(19, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Hooking ");
				builder.AppendFormatted(Record.Tug);
				builder.AppendLiteral(" tug with ");
				builder.AppendFormatted(hook);
				builder.AppendLiteral(".");
			}
			log.Verbose(builder);
		}
	}

	private void OnCatch(Fish fish, ushort size, byte amount, bool large, bool collectible)
	{
		Step |= CatchSteps.FishCaught;
		Record.Catch = fish;
		Record.Size = size;
		Record.Amount = amount;
		if (large)
		{
			Record.Flags |= Effects.Large;
		}
		if (collectible)
		{
			Record.Flags |= Effects.Collectible;
		}
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.VerboseInterpolatedStringHandler builder = new Logger.VerboseInterpolatedStringHandler(18, 5, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("Caught ");
			builder.AppendFormatted(amount);
			builder.AppendLiteral(" ");
			builder.AppendFormatted(large ? "large " : string.Empty);
			builder.AppendFormatted(collectible ? "collectible " : string.Empty);
			builder.AppendFormatted(Record.Catch.Name[(ClientLanguage)1]);
			builder.AppendLiteral(" of size ");
			builder.AppendFormatted((float)(int)size / 10f, "F1");
			builder.AppendLiteral(".");
		}
		log.Verbose(builder);
	}

	private void OnMooch()
	{
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		FishingSpot fishingSpot = Record.FishingSpot;
		Reset();
		Record.TimeStamp = GatherBuddy.Time.ServerTime;
		Timer.Start();
		Step = CatchSteps.BeganFishing | CatchSteps.Mooch;
		CheckBuffs();
		CheckStats();
		Record.Bait = ((LastCatch != null) ? new Bait(LastCatch.ItemData) : GetCurrentBait());
		Record.FishingSpot = fishingSpot;
		if (Record.HasSpot)
		{
			Step |= CatchSteps.IdentifiedSpot;
		}
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.VerboseInterpolatedStringHandler builder = new Logger.VerboseInterpolatedStringHandler(19, 2, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("Mooching with ");
			builder.AppendFormatted(Record.Bait.Name);
			builder.AppendLiteral(" at ");
			builder.AppendFormatted(fishingSpot?.Name ?? "Undiscovered Fishing Hole");
			builder.AppendLiteral(".");
		}
		log.Verbose(builder);
	}

	private void OnFishingStop()
	{
		if (Timer.IsRunning)
		{
			Timer.Stop();
		}
		else if (Step.HasFlag(CatchSteps.BeganFishing))
		{
			Record.Bite = (ushort)Math.Clamp(Timer.ElapsedMilliseconds, 0L, 65535L);
			UpdateLure();
			if (!Record.VerifyValidity())
			{
				Record.Flags &= ~Effects.Valid;
			}
			Step = CatchSteps.None;
			if (GatherBuddy.Config.StoreFishRecords)
			{
				Add(Record);
			}
		}
	}

	private void OnFrameworkUpdate(IFramework _)
	{
		if (GatherBuddy.Config.AutoGatherConfig.FishDataCollection && UploadTaskReady && NextRemoteRecordsUpdate < DateTime.Now)
		{
			CancellationToken token = RemoteRecordsCancellationTokenSource.Token;
			RemoteRecordsUploadTask = Task.Run(() => UploadLocalRecords(token), token);
		}
		TimedSave();
		UpdateLureStatus();
		FishingState fishingState = GatherBuddy.EventFramework.FishingState;
		if (LastState != fishingState)
		{
			LastState = fishingState;
			switch (fishingState)
			{
			case FishingState.Bite:
				OnBite();
				break;
			case FishingState.Reeling:
				Step |= CatchSteps.FishReeled;
				break;
			case FishingState.Quit:
			case FishingState.PoleReady:
				OnFishingStop();
				break;
			case FishingState.PullPoleIn:
				Step |= CatchSteps.NoMoreHook;
				break;
			}
		}
	}

	private void UpdateLureStatus()
	{
		IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
		IStatus val = ((localPlayer != null) ? ((IEnumerable<IStatus>)((IBattleChara)localPlayer).StatusList).FirstOrDefault((Func<IStatus, bool>)delegate(IStatus s)
		{
			uint statusId = s.StatusId;
			return statusId - 3972 <= 1;
		}) : null);
		if (val != null && val.Param != _currentLureStack)
		{
			_currentLureStack = (byte)val.Param;
			this.UsedLure();
		}
	}

	public void StopRemoteRecordsRequests()
	{
		RemoteRecordsCancellationTokenSource.Cancel();
		WriteRemoteFile();
	}

	public void QueueHistoricalRecords()
	{
		List<FishRecord> list = Records.Where((FishRecord r) => r.PositionDataValid).ToList();
		foreach (FishRecord item in list)
		{
			RecordsToUpload.Enqueue(item);
		}
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(26, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("Queued ");
			builder.AppendFormatted(list.Count());
			builder.AppendLiteral(" records for upload");
		}
		log.Information(builder);
	}

	public (Vector3 Position, Angle Rotation)? GetPositionForFishingSpot(FishingSpot spot)
	{
		IEnumerable<FishRecord> source = from r in RemoteRecords.Union(Records)
			where r.FishingSpot == spot && r.PositionDataValid
			select r;
		if (!source.Any())
		{
			return null;
		}
		int index = _random.Next(0, source.Count());
		FishRecord fishRecord = source.ElementAt(index);
		return (fishRecord.Position, fishRecord.RotationAngle);
	}

	public (Vector3 Position, Angle Rotation)? GetPositionForFishingSpot(FishingSpot spot, Vector3 avoidPosition, float minDistance)
	{
		List<FishRecord> list = (from r in RemoteRecords.Union(Records)
			where r.FishingSpot == spot && r.PositionDataValid
			select r).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		List<FishRecord> list2 = list.Where((FishRecord r) => Vector3.Distance(r.Position, avoidPosition) >= minDistance).ToList();
		FishRecord fishRecord;
		if (list2.Count > 0)
		{
			int index = _random.Next(0, list2.Count);
			fishRecord = list2[index];
		}
		else
		{
			fishRecord = list.OrderByDescending((FishRecord r) => Vector3.Distance(r.Position, avoidPosition)).First();
		}
		return (fishRecord.Position, fishRecord.RotationAngle);
	}

	private async Task UploadLocalRecords(CancellationToken cancellationToken = default(CancellationToken))
	{
		if (RecordsToUpload.Count == 0)
		{
			GatherBuddy.Log.Verbose("No records to upload.");
		}
		else
		{
			bool isEnabled;
			try
			{
				List<FishRecord> records = new List<FishRecord>();
				FishRecord result;
				while (RecordsToUpload.TryDequeue(out result) && records.Count < 100)
				{
					records.Add(result);
				}
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(47, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Uploading ");
					builder.AppendFormatted(records.Count);
					builder.AppendLiteral(" local fish records to remote server.");
				}
				logger.Debug(builder);
				List<SimpleFishRecord> list = new List<SimpleFishRecord>(records.Count);
				foreach (FishRecord item2 in records)
				{
					SimpleFishRecord item = item2.ToSimpleRecord();
					list.Add(item);
				}
				StringContent content = new StringContent(JsonConvert.SerializeObject((object)list), Encoding.UTF8, "application/json");
				using FishRecorderClient client = new FishRecorderClient();
				HttpResponseMessage httpResponseMessage = await client.PostAsync("https://sevxzz9056.execute-api.us-east-1.amazonaws.com/fishwrap", content, cancellationToken);
				if (!httpResponseMessage.IsSuccessStatusCode)
				{
					log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(37, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("Could not upload local fish records: ");
						builder2.AppendFormatted(httpResponseMessage.StatusCode);
					}
					logger2.Error(builder2);
				}
				log = GatherBuddy.Log;
				Logger logger3 = log;
				Logger.InformationInterpolatedStringHandler builder3 = new Logger.InformationInterpolatedStringHandler(46, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder3.AppendLiteral("Uploaded ");
					builder3.AppendFormatted(records.Count);
					builder3.AppendLiteral(" local fish records to remote server.");
				}
				logger3.Information(builder3);
			}
			catch (Exception t)
			{
				Logger log = GatherBuddy.Log;
				Logger logger4 = log;
				Logger.ErrorInterpolatedStringHandler builder4 = new Logger.ErrorInterpolatedStringHandler(37, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder4.AppendLiteral("Could not upload local fish records:\n");
					builder4.AppendFormatted(t);
				}
				logger4.Error(builder4);
			}
		}
		NextRemoteRecordsUpdate = DateTime.Now.AddMinutes(1.0);
	}

	private void LoadRemoteFile()
	{
		//IL_0040: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			using StreamReader streamReader = new StreamReader(typeof(FishRecorder).Assembly.GetManifestResourceStream("GatherBuddy.CustomInfo.fish_records.json") ?? throw new FileNotFoundException("Could not find embedded resource GatherBuddy.CustomInfo.fish_records.json"));
			foreach (SimpleFishRecord item2 in JsonConvert.DeserializeObject<List<SimpleFishRecord>>(streamReader.ReadToEnd()) ?? throw new JsonException("Could not deserialize remote fish records."))
			{
				FishRecord item = FishRecord.FromSimpleRecord(item2);
				RemoteRecords.Add(item);
			}
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(34, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Could not read fish record file ");
				builder.AppendFormatted("fish_records.dat");
				builder.AppendLiteral(":\n");
				builder.AppendFormatted(t);
			}
			log.Error(builder);
		}
	}

	private void WriteRemoteFile()
	{
		FileInfo file = new FileInfo(Path.Combine(FishRecordDirectory.FullName, "GatherBuddy.CustomInfo.fish_records.json"));
		WriteFileInternal(file, remote: true);
	}

	static FishRecorder()
	{
		//IL_003b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0040: Unknown result type (might be due to invalid IL or missing references)
		//IL_0088: Unknown result type (might be due to invalid IL or missing references)
		//IL_008d: Unknown result type (might be due to invalid IL or missing references)
		BaseParam? val = ((IEnumerable)Dalamud.GameData.GetExcelSheet<BaseParam>((ClientLanguage?)(ClientLanguage)1, (string)null)).Cast<BaseParam?>().FirstOrDefault(delegate(BaseParam? r)
		{
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Unknown result type (might be due to invalid IL or missing references)
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0014: Unknown result type (might be due to invalid IL or missing references)
			BaseParam value = r.Value;
			return ((BaseParam)(ref value)).Name == ReadOnlySeString.op_Implicit("Gathering");
		});
		int gatheringIdx;
		BaseParam valueOrDefault;
		if (!val.HasValue)
		{
			gatheringIdx = 72;
		}
		else
		{
			valueOrDefault = val.GetValueOrDefault();
			gatheringIdx = (int)((BaseParam)(ref valueOrDefault)).RowId;
		}
		GatheringIdx = (uint)gatheringIdx;
		val = ((IEnumerable)Dalamud.GameData.GetExcelSheet<BaseParam>((ClientLanguage?)(ClientLanguage)1, (string)null)).Cast<BaseParam?>().FirstOrDefault(delegate(BaseParam? r)
		{
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Unknown result type (might be due to invalid IL or missing references)
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0014: Unknown result type (might be due to invalid IL or missing references)
			BaseParam value = r.Value;
			return ((BaseParam)(ref value)).Name == ReadOnlySeString.op_Implicit("Perception");
		});
		int perceptionIdx;
		if (!val.HasValue)
		{
			perceptionIdx = 73;
		}
		else
		{
			valueOrDefault = val.GetValueOrDefault();
			perceptionIdx = (int)((BaseParam)(ref valueOrDefault)).RowId;
		}
		PerceptionIdx = (uint)perceptionIdx;
	}
}
