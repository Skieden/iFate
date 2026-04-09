using System;
using System.Collections.Generic;
using GatherBuddy.FishTimer;
using GatherBuddy.Models;
using MessagePack.Formatters;

namespace MessagePack;

internal class GeneratedMessagePackResolver : IFormatterResolver
{
	private static class FormatterCache<T>
	{
		internal static readonly IMessagePackFormatter<T> Formatter;

		static FormatterCache()
		{
			object formatter = GeneratedMessagePackResolverGetFormatterHelper.GetFormatter(typeof(T));
			if (formatter != null)
			{
				Formatter = (IMessagePackFormatter<T>)formatter;
			}
		}
	}

	private static class GeneratedMessagePackResolverGetFormatterHelper
	{
		private static readonly Dictionary<Type, int> closedTypeLookup = new Dictionary<Type, int>(2)
		{
			{
				typeof(Effects),
				0
			},
			{
				typeof(FishRecord),
				1
			}
		};

		internal static object GetFormatter(Type t)
		{
			if (closedTypeLookup.TryGetValue(t, out var value))
			{
				return value switch
				{
					0 => new GatherBuddy.Models.EffectsFormatter(), 
					1 => new FishRecord.FishRecordFormatter(), 
					_ => null, 
				};
			}
			return null;
		}
	}

	internal class GatherBuddy
	{
		internal class Models
		{
			internal sealed class EffectsFormatter : IMessagePackFormatter<Effects>, IMessagePackFormatter
			{
				public void Serialize(ref MessagePackWriter writer, Effects value, MessagePackSerializerOptions options)
				{
					writer.Write((uint)value);
				}

				public Effects Deserialize(ref MessagePackReader reader, MessagePackSerializerOptions options)
				{
					return (Effects)reader.ReadUInt32();
				}
			}
		}
	}

	public static readonly IFormatterResolver Instance = new GeneratedMessagePackResolver();

	private GeneratedMessagePackResolver()
	{
	}

	public IMessagePackFormatter<T> GetFormatter<T>()
	{
		return FormatterCache<T>.Formatter;
	}
}
