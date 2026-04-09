using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ElliLib.Log;
using GatherBuddy.AutoHookIntegration.Models;

namespace GatherBuddy.AutoHookIntegration;

public class BiteTimerService
{
	private readonly Dictionary<uint, BiteTimerData> _biteTimers = new Dictionary<uint, BiteTimerData>();

	private bool _isLoaded;

	public bool IsLoaded => _isLoaded;

	public BiteTimerService(string pluginConfigDirectory)
	{
		LoadBiteTimers(pluginConfigDirectory);
	}

	private void LoadBiteTimers(string pluginConfigDirectory)
	{
		bool isEnabled;
		try
		{
			string text = FindAutoHookBiteTimersFile(pluginConfigDirectory);
			if (text == null)
			{
				GatherBuddy.Log.Warning("[BiteTimerService] AutoHook bitetimers.json not found. Bite timers will not be available for preset generation.");
				return;
			}
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(45, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[BiteTimerService] Loading bite timers from: ");
				builder.AppendFormatted(text);
			}
			logger.Debug(builder);
			List<BiteTimerData> list = JsonSerializer.Deserialize<List<BiteTimerData>>(File.ReadAllText(text));
			if (list == null)
			{
				GatherBuddy.Log.Error("[BiteTimerService] Failed to deserialize bitetimers.json");
				return;
			}
			foreach (BiteTimerData item in list)
			{
				_biteTimers[item.ItemId] = item;
			}
			_isLoaded = true;
			log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.InformationInterpolatedStringHandler builder2 = new Logger.InformationInterpolatedStringHandler(52, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[BiteTimerService] Loaded ");
				builder2.AppendFormatted(_biteTimers.Count);
				builder2.AppendLiteral(" bite timers from AutoHook");
			}
			logger2.Information(builder2);
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger3 = log;
			Logger.ErrorInterpolatedStringHandler builder3 = new Logger.ErrorInterpolatedStringHandler(46, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder3.AppendLiteral("[BiteTimerService] Error loading bite timers: ");
				builder3.AppendFormatted(ex.Message);
			}
			logger3.Error(builder3);
		}
	}

	private string? FindAutoHookBiteTimersFile(string pluginConfigDirectory)
	{
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(pluginConfigDirectory).Parent?.Parent;
			if (directoryInfo == null || !directoryInfo.Exists)
			{
				GatherBuddy.Log.Debug("[BiteTimerService] Could not find XIVLauncher root directory");
				return null;
			}
			string path = Path.Combine(directoryInfo.FullName, "installedPlugins", "AutoHook");
			if (!Directory.Exists(path))
			{
				GatherBuddy.Log.Debug("[BiteTimerService] AutoHook plugin directory not found");
				return null;
			}
			string[] array = (from d in Directory.GetDirectories(path)
				orderby d descending
				select d).ToArray();
			for (int num = 0; num < array.Length; num++)
			{
				string text = Path.Combine(array[num], "Data", "FishData", "bitetimers.json");
				if (File.Exists(text))
				{
					return text;
				}
			}
			GatherBuddy.Log.Debug("[BiteTimerService] bitetimers.json not found in any AutoHook version directory");
			return null;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(53, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[BiteTimerService] Error finding AutoHook directory: ");
				builder.AppendFormatted(ex.Message);
			}
			log.Error(builder);
			return null;
		}
	}

	public BiteTimerData? GetBiteTimers(uint fishItemId)
	{
		if (!_isLoaded)
		{
			return null;
		}
		return _biteTimers.GetValueOrDefault(fishItemId);
	}
}
