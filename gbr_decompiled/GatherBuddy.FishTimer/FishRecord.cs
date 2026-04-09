using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Numerics;
using Dalamud.Game;
using GatherBuddy.Classes;
using GatherBuddy.Enums;
using GatherBuddy.Models;
using GatherBuddy.Structs;
using GatherBuddy.Time;
using GatherBuddy.Utilities;
using Lumina.Excel.Sheets;
using MessagePack;
using MessagePack.Formatters;
using Newtonsoft.Json;

namespace GatherBuddy.FishTimer;

[MessagePackObject(false, AllowPrivate = true)]
public class FishRecord
{
	public struct JsonStruct
	{
		public ushort Gathering;

		public ushort Perception;

		public bool Valid;

		public int TimeStamp;

		public uint BaitItemId;

		public ushort FishingSpotId;

		public bool Snagging;

		public bool Chum;

		public bool Intuition;

		public bool FishEyes;

		public bool IdenticalCast;

		public bool SurfaceSlap;

		public bool PrizeCatch;

		public bool Patience;

		public bool Patience2;

		public bool BigGameFishing;

		public byte AmbitiousLure;

		public byte ModestLure;

		public ushort BiteTime;

		public BiteType Tug;

		public HookSet HookSet;

		public uint CatchItemId;

		public byte Amount;

		public float Size;

		public bool Collectible;

		public bool Large;

		public bool ValidLure;

		public float X;

		public float Y;

		public float Z;

		public float Rotation;

		public Guid Id;

		public uint WorldId;
	}

	internal sealed class FishRecordFormatter : IMessagePackFormatter<FishRecord>, IMessagePackFormatter
	{
		public void Serialize(ref MessagePackWriter writer, FishRecord value, MessagePackSerializerOptions options)
		{
			if (value == null)
			{
				writer.WriteNil();
				return;
			}
			IFormatterResolver resolver = options.Resolver;
			writer.WriteArrayHeader(18);
			writer.Write(value._bait);
			writer.Write(value._catch);
			writer.Write(value.ContentIdHash);
			writer.Write(value._timeStamp);
			resolver.GetFormatterWithVerify<Effects>().Serialize(ref writer, value.Flags, options);
			writer.Write(value.Bite);
			writer.Write(value.Perception);
			writer.Write(value.Gathering);
			writer.Write(value.Size);
			writer.Write(value._fishingSpot);
			writer.Write(value._tugAndHook);
			writer.Write(value.Amount);
			writer.Write(value._x);
			writer.Write(value._y);
			writer.Write(value._z);
			writer.Write(value._rotation);
			resolver.GetFormatterWithVerify<Guid>().Serialize(ref writer, value.Id, options);
			writer.Write(value._worldId);
		}

		public FishRecord Deserialize(ref MessagePackReader reader, MessagePackSerializerOptions options)
		{
			if (reader.TryReadNil())
			{
				return null;
			}
			options.Security.DepthStep(ref reader);
			IFormatterResolver resolver = options.Resolver;
			int num = reader.ReadArrayHeader();
			FishRecord fishRecord = new FishRecord();
			for (int i = 0; i < num; i++)
			{
				switch (i)
				{
				case 0:
					fishRecord._bait = reader.ReadUInt32();
					break;
				case 1:
					fishRecord._catch = reader.ReadUInt32();
					break;
				case 2:
					fishRecord.ContentIdHash = reader.ReadInt32();
					break;
				case 3:
					fishRecord._timeStamp = reader.ReadInt32();
					break;
				case 4:
					fishRecord.Flags = resolver.GetFormatterWithVerify<Effects>().Deserialize(ref reader, options);
					break;
				case 5:
					fishRecord.Bite = reader.ReadUInt16();
					break;
				case 6:
					fishRecord.Perception = reader.ReadUInt16();
					break;
				case 7:
					fishRecord.Gathering = reader.ReadUInt16();
					break;
				case 8:
					fishRecord.Size = reader.ReadUInt16();
					break;
				case 9:
					fishRecord._fishingSpot = reader.ReadUInt16();
					break;
				case 10:
					fishRecord._tugAndHook = reader.ReadByte();
					break;
				case 11:
					fishRecord.Amount = reader.ReadByte();
					break;
				case 12:
					fishRecord._x = reader.ReadSingle();
					break;
				case 13:
					fishRecord._y = reader.ReadSingle();
					break;
				case 14:
					fishRecord._z = reader.ReadSingle();
					break;
				case 15:
					fishRecord._rotation = reader.ReadSingle();
					break;
				case 16:
					fishRecord.Id = resolver.GetFormatterWithVerify<Guid>().Deserialize(ref reader, options);
					break;
				case 17:
					fishRecord._worldId = reader.ReadUInt32();
					break;
				default:
					reader.Skip();
					break;
				}
			}
			reader.Depth--;
			return fishRecord;
		}
	}

	public const ushort MinBiteTime = 1000;

	public const ushort MaxBiteTime = 65000;

	public const byte Version = 2;

	public const int Version1ByteLength = 32;

	public const int Version2ByteLength = 68;

	public const int ByteLength = 68;

	public static readonly Effects ValidEffects = Enum.GetValues<Effects>().Aggregate((Effects a, Effects b) => a | b);

	[Key(0)]
	private uint _bait;

	[Key(1)]
	private uint _catch;

	[Key(3)]
	private int _timeStamp;

	[Key(9)]
	private ushort _fishingSpot;

	[Key(10)]
	private byte _tugAndHook;

	[Key(12)]
	private float _x;

	[Key(13)]
	private float _y;

	[Key(14)]
	private float _z;

	[Key(15)]
	private float _rotation;

	[Key(17)]
	private uint _worldId;

	[Key(2)]
	public int ContentIdHash { get; set; }

	[Key(4)]
	public Effects Flags { get; set; }

	[Key(5)]
	public ushort Bite { get; set; }

	[Key(6)]
	public ushort Perception { get; set; }

	[Key(7)]
	public ushort Gathering { get; set; }

	[Key(8)]
	public ushort Size { get; set; }

	[Key(11)]
	public byte Amount { get; set; }

	[Key(16)]
	public Guid Id { get; set; } = Guid.NewGuid();

	[NotMapped]
	[IgnoreMember]
	[JsonIgnore]
	public World World
	{
		get
		{
			//IL_001a: Unknown result type (might be due to invalid IL or missing references)
			return Dalamud.GameData.GetExcelSheet<World>((ClientLanguage?)null, (string)null).GetRow(_worldId);
		}
		set
		{
			_worldId = ((World)(ref value)).RowId;
		}
	}

	[NotMapped]
	[IgnoreMember]
	[JsonIgnore]
	public TimeStamp TimeStamp
	{
		get
		{
			return new TimeStamp((long)_timeStamp * 1000L);
		}
		set
		{
			_timeStamp = (int)(value.Time / 1000);
		}
	}

	[NotMapped]
	[IgnoreMember]
	[JsonIgnore]
	public Vector3 Position
	{
		get
		{
			return new Vector3(_x, _y, _z);
		}
		set
		{
			_x = value.X;
			_y = value.Y;
			_z = value.Z;
		}
	}

	[NotMapped]
	[IgnoreMember]
	[JsonIgnore]
	public Angle RotationAngle
	{
		get
		{
			return new Angle(_rotation);
		}
		set
		{
			_rotation = value.Rad;
		}
	}

	[IgnoreMember]
	public bool PositionDataValid
	{
		get
		{
			if (_x != 0f && _y != 0f && _z != 0f)
			{
				return _rotation != 0f;
			}
			return false;
		}
	}

	[NotMapped]
	[IgnoreMember]
	[JsonIgnore]
	public FishingSpot? FishingSpot
	{
		get
		{
			if (!HasSpot)
			{
				return null;
			}
			return GatherBuddy.GameData.FishingSpots.GetValueOrDefault(_fishingSpot);
		}
		set
		{
			_fishingSpot = (ushort)(value?.Id ?? 0);
		}
	}

	[IgnoreMember]
	public bool HasSpot => _fishingSpot != 0;

	[NotMapped]
	[IgnoreMember]
	[JsonIgnore]
	public Bait Bait
	{
		get
		{
			//IL_0047: Unknown result type (might be due to invalid IL or missing references)
			if (!HasBait)
			{
				return global::GatherBuddy.Structs.Bait.Unknown;
			}
			if (!GatherBuddy.GameData.Bait.TryGetValue(_bait, out Bait value))
			{
				if (!GatherBuddy.GameData.Fishes.TryGetValue(_bait, out Fish value2))
				{
					return global::GatherBuddy.Structs.Bait.Unknown;
				}
				return new Bait(value2.ItemData);
			}
			return value;
		}
		set
		{
			_bait = value.Id;
		}
	}

	[IgnoreMember]
	public bool HasBait => _bait != 0;

	[NotMapped]
	[IgnoreMember]
	[JsonIgnore]
	public Fish? Catch
	{
		get
		{
			if (!HasCatch)
			{
				return null;
			}
			return GatherBuddy.GameData.Fishes.GetValueOrDefault(_catch);
		}
		set
		{
			_catch = value?.ItemId ?? 0;
		}
	}

	[IgnoreMember]
	public uint CatchId => _catch;

	[IgnoreMember]
	public uint BaitId => _bait;

	[IgnoreMember]
	public ushort SpotId => _fishingSpot;

	[IgnoreMember]
	public bool HasCatch => _catch != 0;

	[IgnoreMember]
	public BiteType Tug => (_tugAndHook & 0xF) switch
	{
		0 => BiteType.None, 
		1 => BiteType.Weak, 
		2 => BiteType.Strong, 
		3 => BiteType.Legendary, 
		_ => BiteType.Unknown, 
	};

	[IgnoreMember]
	public HookSet Hook => (_tugAndHook >> 4) switch
	{
		0 => HookSet.None, 
		1 => HookSet.Hook, 
		2 => HookSet.Precise, 
		3 => HookSet.Powerful, 
		4 => HookSet.DoubleHook, 
		5 => HookSet.TripleHook, 
		7 => HookSet.Stellar, 
		_ => HookSet.Unknown, 
	};

	public void SetTugHook(BiteType bite, HookSet set)
	{
		int num = (bite switch
		{
			BiteType.None => 0, 
			BiteType.Weak => 1, 
			BiteType.Strong => 2, 
			BiteType.Legendary => 3, 
			_ => 4, 
		}) | (set switch
		{
			HookSet.None => 0, 
			HookSet.Hook => 16, 
			HookSet.Precise => 32, 
			HookSet.Powerful => 48, 
			HookSet.DoubleHook => 64, 
			HookSet.TripleHook => 80, 
			HookSet.Stellar => 112, 
			_ => 96, 
		});
		_tugAndHook = (byte)num;
	}

	public bool Escaped()
	{
		if (Hook != HookSet.None)
		{
			return Tug != BiteType.None;
		}
		return false;
	}

	public bool MissedChance()
	{
		if (Tug != BiteType.None)
		{
			return Hook == HookSet.None;
		}
		return false;
	}

	public bool NothingHooked()
	{
		if (Hook == HookSet.None)
		{
			return Tug != BiteType.None;
		}
		return false;
	}

	public SimpleFishRecord ToSimpleRecord()
	{
		return new SimpleFishRecord
		{
			Id = Id,
			BaitId = _bait,
			CatchId = _catch,
			Timestamp = _timeStamp,
			Effects = Flags,
			Bite = Bite,
			Perception = Perception,
			Gathering = Gathering,
			FishingSpot = _fishingSpot,
			TugAndHook = _tugAndHook,
			Amount = Amount,
			PositionX = _x,
			PositionY = _y,
			PositionZ = _z,
			Rotation = _rotation
		};
	}

	public static FishRecord FromSimpleRecord(SimpleFishRecord simpleRecord)
	{
		return new FishRecord
		{
			Id = simpleRecord.Id,
			_bait = simpleRecord.BaitId,
			_catch = simpleRecord.CatchId,
			_timeStamp = simpleRecord.Timestamp,
			Flags = simpleRecord.Effects,
			Bite = simpleRecord.Bite,
			Perception = simpleRecord.Perception,
			Gathering = simpleRecord.Gathering,
			_fishingSpot = simpleRecord.FishingSpot,
			_tugAndHook = simpleRecord.TugAndHook,
			Amount = simpleRecord.Amount,
			_x = simpleRecord.PositionX,
			_y = simpleRecord.PositionY,
			_z = simpleRecord.PositionZ,
			_rotation = simpleRecord.Rotation
		};
	}

	public JsonStruct ToJson()
	{
		return new JsonStruct
		{
			Gathering = Gathering,
			Perception = Perception,
			Valid = Flags.HasFlag(Effects.Valid),
			TimeStamp = _timeStamp,
			BaitItemId = BaitId,
			FishingSpotId = SpotId,
			Snagging = Flags.HasFlag(Effects.Snagging),
			Chum = Flags.HasFlag(Effects.Chum),
			Intuition = Flags.HasFlag(Effects.Intuition),
			FishEyes = Flags.HasFlag(Effects.FishEyes),
			IdenticalCast = Flags.HasFlag(Effects.IdenticalCast),
			SurfaceSlap = Flags.HasFlag(Effects.SurfaceSlap),
			PrizeCatch = Flags.HasFlag(Effects.PrizeCatch),
			Patience = Flags.HasFlag(Effects.Patience),
			Patience2 = Flags.HasFlag(Effects.Patience2),
			BigGameFishing = Flags.HasFlag(Effects.BigGameFishing),
			AmbitiousLure = Flags.AmbitiousLure(),
			ModestLure = Flags.ModestLure(),
			ValidLure = Flags.HasValidLure(),
			BiteTime = Bite,
			Tug = Tug,
			HookSet = Hook,
			CatchItemId = CatchId,
			Amount = Amount,
			Size = (float)(int)Size / 10f,
			Collectible = Flags.HasFlag(Effects.Collectible),
			Large = Flags.HasFlag(Effects.Large),
			X = _x,
			Y = _y,
			Z = _z,
			Rotation = _rotation,
			Id = Id,
			WorldId = _worldId
		};
	}

	private static ushort From2Bytes(ReadOnlySpan<byte> bytes, int from)
	{
		return (ushort)(bytes[from] | (bytes[from + 1] << 8));
	}

	private static uint From4Bytes(ReadOnlySpan<byte> bytes, int from)
	{
		return (uint)(bytes[from] | (bytes[from + 1] << 8) | (bytes[from + 2] << 16) | (bytes[from + 3] << 24));
	}

	private bool VerifyData()
	{
		TimeStamp timeStamp = TimeStamp;
		if (timeStamp < TimeStamp.Epoch || timeStamp > GatherBuddy.Time.ServerTime)
		{
			return false;
		}
		if (_bait != 0 && Bait.Equals(global::GatherBuddy.Structs.Bait.Unknown))
		{
			return false;
		}
		if (_catch != 0 && Catch == null)
		{
			return false;
		}
		if (_fishingSpot != 0 && FishingSpot == null)
		{
			return false;
		}
		if ((Flags & ~ValidEffects) != Effects.None)
		{
			return false;
		}
		if ((_tugAndHook & 0xF) > 4 || _tugAndHook >> 4 > 7)
		{
			return false;
		}
		return true;
	}

	public bool VerifyValidity()
	{
		if (!Flags.HasFlag(Effects.Valid))
		{
			return false;
		}
		bool flag = _bait == 0 || TimeStamp <= TimeStamp.Epoch || TimeStamp > GatherBuddy.Time.ServerTime;
		if (!flag)
		{
			ushort bite = Bite;
			bool flag2 = ((bite < 1000 || bite > 65000) ? true : false);
			flag = flag2;
		}
		if (flag || Gathering == 0 || _fishingSpot == 0)
		{
			return false;
		}
		if ((Flags & (Effects.AmbitiousLure1 | Effects.AmbitiousLure2)) != Effects.None && (Flags & (Effects.ModestLure1 | Effects.ModestLure2)) != Effects.None)
		{
			return false;
		}
		if (Flags.HasValidLure() && !Flags.HasLure())
		{
			return false;
		}
		if (_catch == 0 && (Amount > 0 || Size != 0 || Flags.HasFlag(Effects.Collectible | Effects.Large)))
		{
			return false;
		}
		flag = _catch != 0;
		if (flag)
		{
			bool flag2 = Amount == 0 || Size == 0;
			if (!flag2)
			{
				BiteType tug = Tug;
				bool flag3 = ((tug == BiteType.Unknown || tug == BiteType.None) ? true : false);
				flag2 = flag3;
			}
			bool flag4 = flag2;
			if (!flag4)
			{
				HookSet hook = Hook;
				bool flag3 = ((hook == HookSet.Unknown || hook == HookSet.None) ? true : false);
				flag4 = flag3;
			}
			flag = flag4;
		}
		if (flag)
		{
			return false;
		}
		flag = !Flags.HasFlag(Effects.Patience) && !Flags.HasFlag(Effects.Patience2);
		if (flag)
		{
			HookSet hook = Hook;
			bool flag4 = hook - 1 <= HookSet.Precise;
			flag = flag4;
		}
		if (flag)
		{
			return false;
		}
		flag = Amount > 1;
		if (flag)
		{
			HookSet hook = Hook;
			bool flag4 = hook - 4 <= HookSet.Precise;
			flag = !flag4;
		}
		if (flag)
		{
			return false;
		}
		if (_catch != 0 && Flags.HasFlag(Effects.PrizeCatch) && !Flags.HasFlag(Effects.Large))
		{
			return false;
		}
		if (Flags.HasFlag(Effects.Patience) && Flags.HasFlag(Effects.Patience2))
		{
			return false;
		}
		return true;
	}

	public static bool FromBytesV1(ReadOnlySpan<byte> bytes, int from, out FishRecord record)
	{
		record = new FishRecord();
		if (bytes.Length < from + 32)
		{
			return false;
		}
		record._bait = From4Bytes(bytes, from);
		record._catch = From4Bytes(bytes, from += 4);
		record.ContentIdHash = (int)From4Bytes(bytes, from += 4);
		record._timeStamp = (int)From4Bytes(bytes, from += 4);
		record.Flags = (Effects)From4Bytes(bytes, from += 4);
		record.Bite = From2Bytes(bytes, from += 4);
		record.Perception = From2Bytes(bytes, from += 2);
		record.Gathering = From2Bytes(bytes, from += 2);
		record.Size = From2Bytes(bytes, from += 2);
		record._fishingSpot = From2Bytes(bytes, from += 2);
		record._tugAndHook = bytes[from += 2];
		record.Amount = bytes[++from];
		return record.VerifyData();
	}
}
