using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;
using Dalamud.Game;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.WKS;
using GatherBuddy.Classes;
using GatherBuddy.Enums;
using GatherBuddy.SeFunctions;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace GatherBuddy.FishTimer.Parser;

public class FishingParser : IDisposable
{
	private delegate bool UseActionDelegate(nint manager, ActionType actionType, uint actionId, ulong targetId, uint a4, uint a5, uint a6, nint a7);

	private readonly struct Regexes
	{
		private static readonly Lazy<Regexes> English = new Lazy<Regexes>(() => new Regexes
		{
			Cast = new Regex("(?:You cast your|.*? casts (?:her|his)) line (?:on|in|at) (?<FishingSpot>.+)\\.", RegexOptions.ExplicitCapture | RegexOptions.Compiled | RegexOptions.NonBacktracking),
			AreaDiscovered = new Regex(".*?(on|at) (?<FishingSpot>.+) is added to your fishing log\\.", RegexOptions.ExplicitCapture | RegexOptions.Compiled | RegexOptions.NonBacktracking),
			Mooch = new Regex("line with the fish still hooked.", RegexOptions.ExplicitCapture | RegexOptions.Compiled | RegexOptions.NonBacktracking),
			Undiscovered = "undiscovered fishing hole"
		});

		private static readonly Lazy<Regexes> German = new Lazy<Regexes>(() => new Regexes
		{
			Cast = new Regex(".*? has?t mit dem Fischen (?<FishingSpotWithArticle>.+) begonnen\\.(?<FishingSpot>invalid)?", RegexOptions.ExplicitCapture | RegexOptions.Compiled | RegexOptions.NonBacktracking),
			AreaDiscovered = new Regex("Die neue Angelstelle (?<FishingSpot>.*) wurde in deinem Fischer-Notizbuch vermerkt\\.", RegexOptions.ExplicitCapture | RegexOptions.Compiled | RegexOptions.NonBacktracking),
			Mooch = new Regex("ha[^\\s]+ die Leine mit", RegexOptions.ExplicitCapture | RegexOptions.Compiled | RegexOptions.NonBacktracking),
			Undiscovered = "unerforschten Angelplatz"
		});

		private static readonly Lazy<Regexes> French = new Lazy<Regexes>(() => new Regexes
		{
			Cast = new Regex(".*? commencez? à pêcher\\.\\s*Point de pêche: (?<FishingSpot>.+)\\.", RegexOptions.ExplicitCapture | RegexOptions.Compiled | RegexOptions.NonBacktracking),
			AreaDiscovered = new Regex("Vous notez le banc de poissons “(?<FishingSpot>.+)” dans votre carnet\\.", RegexOptions.ExplicitCapture | RegexOptions.Compiled | RegexOptions.NonBacktracking),
			Mooch = new Regex("essa[^\\s]+ de pêcher au vif avec", RegexOptions.ExplicitCapture | RegexOptions.Compiled | RegexOptions.NonBacktracking),
			Undiscovered = "Zone de pêche inconnue"
		});

		private static readonly Lazy<Regexes> Japanese = new Lazy<Regexes>(() => new Regexes
		{
			Cast = new Regex(".+\\u306f(?<FishingSpot>.+)で釣りを開始した。", RegexOptions.ExplicitCapture | RegexOptions.Compiled | RegexOptions.NonBacktracking),
			AreaDiscovered = new Regex("釣り手帳に新しい釣り場「(?<FishingSpot>.+)」の情報を記録した！", RegexOptions.ExplicitCapture | RegexOptions.Compiled | RegexOptions.NonBacktracking),
			Mooch = new Regex("は釣り上げた.+を慎重に投げ込み、泳がせ釣りを試みた。", RegexOptions.ExplicitCapture | RegexOptions.Compiled | RegexOptions.NonBacktracking),
			Undiscovered = "未知の釣り場"
		});

		public Regex Cast { get; private init; }

		public string Undiscovered { get; private init; }

		public Regex AreaDiscovered { get; private init; }

		public Regex Mooch { get; private init; }

		public static Regexes FromLanguage(ClientLanguage lang)
		{
			//IL_0000: Unknown result type (might be due to invalid IL or missing references)
			//IL_0016: Expected I4, but got Unknown
			return (int)lang switch
			{
				1 => English.Value, 
				2 => German.Value, 
				3 => French.Value, 
				0 => Japanese.Value, 
				_ => throw new InvalidEnumArgumentException(), 
			};
		}
	}

	private readonly Hook<UpdateCatchDelegate>? _catchHook;

	private readonly Hook<UseActionDelegate>? _hookHook;

	public readonly Dictionary<string, FishingSpot> FishingSpotNames;

	private readonly Regexes _regexes = Regexes.FromLanguage(GatherBuddy.Language);

	private const XivChatType FishingMessage = (XivChatType)2243;

	public event Action<FishingSpot?>? BeganFishing;

	public event Action? BeganMooching;

	public event Action<Fish, ushort, byte, bool, bool>? CaughtFish;

	public event Action<FishingSpot>? IdentifiedSpot;

	public event Action<HookSet>? HookedIn;

	public unsafe FishingParser(IGameInteropProvider provider)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		FishingSpotNames = SetupFishingSpotNames();
		_catchHook = new UpdateFishCatch(Dalamud.SigScanner).CreateHook(provider, OnCatchUpdate);
		nint useAction = (nint)MemberFunctionPointers.UseAction;
		_hookHook = provider.HookFromAddress<UseActionDelegate>((IntPtr)useAction, (UseActionDelegate)OnUseAction, (HookBackend)0);
	}

	public void Enable()
	{
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Expected O, but got Unknown
		_hookHook?.Enable();
		_catchHook?.Enable();
		Dalamud.Chat.CheckMessageHandled += new OnCheckMessageHandledDelegate(OnMessageDelegate);
	}

	public void Disable()
	{
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Expected O, but got Unknown
		_catchHook?.Disable();
		_hookHook?.Disable();
		Dalamud.Chat.CheckMessageHandled -= new OnCheckMessageHandledDelegate(OnMessageDelegate);
	}

	public void Dispose()
	{
		Disable();
		_catchHook?.Dispose();
		_hookHook?.Dispose();
	}

	private void OnCatchUpdate(nint module, uint fishId, bool large, ushort size, byte amount, byte level, byte unk7, byte unk8, byte unk9, byte unk10, byte unk11, byte unk12)
	{
		if (!GatherBuddy.Config.HideFishSizePopup)
		{
			_catchHook.Original(module, fishId, large, size, amount, level, unk7, unk8, unk9, unk10, unk11, unk12);
		}
		bool arg = false;
		if (fishId > 500000)
		{
			fishId -= 500000;
			arg = true;
		}
		if (!GatherBuddy.GameData.Fishes.TryGetValue(fishId, out Fish value))
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(24, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Unknown fish id ");
				builder.AppendFormatted(fishId);
				builder.AppendLiteral(" caught.");
			}
			log.Error(builder);
		}
		else
		{
			this.CaughtFish?.Invoke(value, size, amount, large, arg);
		}
	}

	private bool OnUseAction(nint manager, ActionType actionType, uint actionId, ulong targetId, uint a4, uint a5, uint a6, nint a7)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0002: Invalid comparison between Unknown and I4
		//IL_00c8: Unknown result type (might be due to invalid IL or missing references)
		if ((int)actionType == 1)
		{
			switch (actionId)
			{
			case 296u:
				this.HookedIn?.Invoke(HookSet.Hook);
				break;
			case 269u:
				this.HookedIn?.Invoke(HookSet.DoubleHook);
				break;
			case 4103u:
				this.HookedIn?.Invoke(HookSet.Powerful);
				break;
			case 4179u:
				this.HookedIn?.Invoke(HookSet.Precise);
				break;
			case 27523u:
				this.HookedIn?.Invoke(HookSet.TripleHook);
				break;
			case 41278u:
				this.HookedIn?.Invoke(HookSet.Stellar);
				break;
			}
		}
		return _hookHook.Original(manager, actionType, actionId, targetId, a4, a5, a6, a7);
	}

	private static Dictionary<string, FishingSpot> SetupFishingSpotNames()
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Invalid comparison between Unknown and I4
		if ((int)GatherBuddy.Language != 2)
		{
			return (from fs in GatherBuddy.GameData.FishingSpots.Values
				where !fs.Spearfishing
				group fs by fs.Name.ToLowerInvariant()).ToDictionary((IGrouping<string, FishingSpot> g) => g.Key, (IGrouping<string, FishingSpot> g) => g.First());
		}
		return SetupFishingSpotNamesGerman();
	}

	private static Dictionary<string, FishingSpot> SetupFishingSpotNamesGerman()
	{
		//IL_0068: Unknown result type (might be due to invalid IL or missing references)
		//IL_006d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0071: Unknown result type (might be due to invalid IL or missing references)
		//IL_0076: Unknown result type (might be due to invalid IL or missing references)
		//IL_007f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0084: Unknown result type (might be due to invalid IL or missing references)
		//IL_0088: Unknown result type (might be due to invalid IL or missing references)
		//IL_008d: Unknown result type (might be due to invalid IL or missing references)
		Dictionary<string, FishingSpot> dictionary = new Dictionary<string, FishingSpot>();
		ExcelSheet<PlaceName> excelSheet = Dalamud.GameData.GetExcelSheet<PlaceName>((ClientLanguage?)(ClientLanguage)2, (string)null);
		foreach (FishingSpot item in GatherBuddy.GameData.FishingSpots.Values.Where((FishingSpot fs) => !fs.Spearfishing))
		{
			FishingSpot value = item.FishingSpotData.Value;
			PlaceName row = excelSheet.GetRow(((FishingSpot)(ref value)).PlaceName.RowId);
			ReadOnlySpan<byte> span = ((PlaceName)(ref row)).Unknown0.Data.Span;
			if (span.Length > 0)
			{
				int num = span[6] - 1;
				int num2 = 9 + num;
				int length = span[num2 - 1] - 1;
				string key = ((object)SeString.Parse(span.Slice(7, num))).ToString().ToLowerInvariant();
				string key2 = ((object)SeString.Parse(span.Slice(num2, length))).ToString().ToLowerInvariant();
				dictionary[key] = item;
				dictionary[key2] = item;
				dictionary[item.Name] = item;
			}
		}
		return dictionary;
	}

	private static string FishingSpotNameHacks(string lowerName)
	{
		if (lowerName == "flounders' floor")
		{
			return "the flounders' floor";
		}
		return lowerName;
	}

	private void HandleCastMatch(Match match, ushort? cosmicMissionHack = null)
	{
		//IL_00b3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b9: Invalid comparison between Unknown and I4
		Group obj = match.Groups["FishingSpot"];
		string text = (obj.Success ? FishingSpotNameHacks(obj.Value.ToLowerInvariant()) : match.Groups["FishingSpotWithArticle"].Value.ToLowerInvariant());
		if (cosmicMissionHack.HasValue)
		{
			text += $" ({cosmicMissionHack.Value:D5})";
		}
		if (FishingSpotNames.TryGetValue(text, out FishingSpot value))
		{
			this.BeganFishing?.Invoke(value);
			return;
		}
		if ((int)GatherBuddy.Language == 1 && text.StartsWith("the "))
		{
			Dictionary<string, FishingSpot> fishingSpotNames = FishingSpotNames;
			string text2 = text;
			if (fishingSpotNames.TryGetValue(text2.Substring(4, text2.Length - 4), out value))
			{
				this.BeganFishing?.Invoke(value);
				return;
			}
		}
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(42, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("Began fishing at unknown fishing spot: \"");
			builder.AppendFormatted(text);
			builder.AppendLiteral("\".");
		}
		log.Error(builder);
	}

	private void HandleSpotDiscoveredMatch(Match match)
	{
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Invalid comparison between Unknown and I4
		string text = match.Groups["FishingSpot"].Value.ToLowerInvariant();
		if (FishingSpotNames.TryGetValue(text, out FishingSpot value))
		{
			this.IdentifiedSpot?.Invoke(value);
			return;
		}
		if ((int)GatherBuddy.Language == 1 && text.StartsWith("the "))
		{
			Dictionary<string, FishingSpot> fishingSpotNames = FishingSpotNames;
			string text2 = text;
			if (fishingSpotNames.TryGetValue(text2.Substring(4, text2.Length - 4), out value))
			{
				this.IdentifiedSpot?.Invoke(value);
				return;
			}
		}
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(36, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("Discovered unknown fishing spot: \"");
			builder.AppendFormatted(text);
			builder.AppendLiteral("\".");
		}
		log.Error(builder);
	}

	private unsafe void OnMessageDelegate(XivChatType type, int timeStamp, ref SeString sender, ref SeString message, ref bool isHandled)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Invalid comparison between Unknown and I4
		//IL_007c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0081: Unknown result type (might be due to invalid IL or missing references)
		//IL_0085: Unknown result type (might be due to invalid IL or missing references)
		//IL_008a: Unknown result type (might be due to invalid IL or missing references)
		if ((int)type != 2243)
		{
			return;
		}
		string textValue = message.TextValue;
		if (textValue.Contains(_regexes.Undiscovered))
		{
			this.BeganFishing?.Invoke(null);
			return;
		}
		Match match = _regexes.Cast.Match(textValue);
		if (match.Success)
		{
			ushort? cosmicMissionHack = null;
			if (GatherBuddy.GameData.Territories.TryGetValue(Dalamud.ClientState.TerritoryType, out Territory value))
			{
				TerritoryType data = value.Data;
				if (((TerritoryType)(ref data)).TerritoryIntendedUse.RowId == 60)
				{
					WKSManager* ptr = WKSManager.Instance();
					if (ptr != null)
					{
						cosmicMissionHack = ((WKSManager)ptr).CurrentMissionUnitRowId;
						Logger log = GatherBuddy.Log;
						bool isEnabled;
						Logger.VerboseInterpolatedStringHandler builder = new Logger.VerboseInterpolatedStringHandler(14, 1, log, out isEnabled);
						if (isEnabled)
						{
							builder.AppendLiteral("Loaded quest: ");
							builder.AppendFormatted(cosmicMissionHack.Value);
						}
						log.Verbose(builder);
					}
				}
			}
			HandleCastMatch(match, cosmicMissionHack);
			return;
		}
		match = _regexes.Mooch.Match(textValue);
		if (match.Success)
		{
			this.BeganMooching?.Invoke();
			return;
		}
		match = _regexes.AreaDiscovered.Match(textValue);
		if (match.Success)
		{
			HandleSpotDiscoveredMatch(match);
		}
	}
}
