using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game;
using GatherBuddy.Classes;

namespace GatherBuddy.Plugin;

public class Identificator
{
	public const int MaxDistance = 4;

	private readonly GameData _data;

	private readonly FrozenDictionary<string, Gatherable>[] _gatherableFromLanguage;

	private readonly FrozenDictionary<string, Fish>[] _fishFromLanguage;

	public Identificator()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Expected I4, but got Unknown
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_0029: Unknown result type (might be due to invalid IL or missing references)
		//IL_002b: Expected I4, but got Unknown
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0033: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Expected I4, but got Unknown
		//IL_0039: Unknown result type (might be due to invalid IL or missing references)
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Expected I4, but got Unknown
		_data = GatherBuddy.GameData;
		ClientLanguage[] source = (ClientLanguage[])(object)new ClientLanguage[4]
		{
			(ClientLanguage)(int)GatherBuddy.Language,
			(ClientLanguage)((GatherBuddy.Language + 1) % 4),
			(ClientLanguage)((GatherBuddy.Language + 2) % 4),
			(ClientLanguage)((GatherBuddy.Language + 3) % 4)
		};
		_gatherableFromLanguage = source.Select(CreateGatherableDictionary).ToArray();
		_fishFromLanguage = source.Select(CreateFishDictionary).ToArray();
	}

	private FrozenDictionary<string, Gatherable> CreateGatherableDictionary(ClientLanguage l)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		Dictionary<string, Gatherable> dictionary = new Dictionary<string, Gatherable>(_data.Gatherables.Count);
		foreach (var (value, text) in _data.Gatherables.Values.Select((Gatherable g) => (g: g, g.Name[l].ToLowerInvariant())))
		{
			if (dictionary.TryAdd(text, value))
			{
				continue;
			}
			for (int num = 2; num < 10; num++)
			{
				if (dictionary.TryAdd(text + $" ({num})", value))
				{
					break;
				}
			}
		}
		return dictionary.ToFrozenDictionary();
	}

	private FrozenDictionary<string, Fish> CreateFishDictionary(ClientLanguage l)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		Dictionary<string, Fish> dictionary = new Dictionary<string, Fish>(_data.Fishes.Count);
		foreach (var (value, text) in _data.Fishes.Values.Select((Fish f) => (f: f, f.Name[l].ToLowerInvariant())))
		{
			if (dictionary.TryAdd(text, value))
			{
				continue;
			}
			for (int num = 2; num < 10; num++)
			{
				if (dictionary.TryAdd(text + $" ({num})", value))
				{
					break;
				}
			}
		}
		return dictionary.ToFrozenDictionary();
	}

	private static bool SearchContains<T>(FrozenDictionary<string, T> dict, string name, out T? ret) where T : class
	{
		ret = null;
		int num = int.MaxValue;
		foreach (var (text2, val2) in dict)
		{
			if (num < 0)
			{
				if (text2.Length < -num && text2.StartsWith(name))
				{
					ret = val2;
					num = -text2.Length;
				}
			}
			else if (text2.Length < num)
			{
				if (text2.Contains(name))
				{
					ret = val2;
					num = ((!text2.StartsWith(name)) ? text2.Length : (-text2.Length));
				}
			}
			else if (text2.StartsWith(name))
			{
				ret = val2;
				num = -text2.Length;
			}
		}
		return ret != null;
	}

	public Gatherable? IdentifyGatherable(string itemName)
	{
		if (itemName.Length == 0)
		{
			return null;
		}
		string text = itemName.ToLowerInvariant();
		FrozenDictionary<string, Gatherable>[] gatherableFromLanguage = _gatherableFromLanguage;
		for (int i = 0; i < gatherableFromLanguage.Length; i++)
		{
			if (gatherableFromLanguage[i].TryGetValue(text, out var value))
			{
				return value;
			}
		}
		if (SearchContains(_gatherableFromLanguage[0], text, out Gatherable ret))
		{
			return ret;
		}
		if (_data.GatherablesTrie.FuzzyFind(text, 4, out Gatherable data) >= 4)
		{
			return null;
		}
		return data;
	}

	public Fish? IdentifyFish(string itemName)
	{
		if (itemName.Length == 0)
		{
			return null;
		}
		string text = itemName.ToLowerInvariant();
		FrozenDictionary<string, Fish>[] fishFromLanguage = _fishFromLanguage;
		for (int i = 0; i < fishFromLanguage.Length; i++)
		{
			if (fishFromLanguage[i].TryGetValue(text, out var value))
			{
				return value;
			}
		}
		if (SearchContains(_fishFromLanguage[0], text, out Fish ret))
		{
			return ret;
		}
		if (_data.FishTrie.FuzzyFind(text, 4, out Fish data) >= 4)
		{
			return null;
		}
		return data;
	}
}
