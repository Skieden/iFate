using System;
using System.Collections.Generic;
using ElliLib.Log;
using GatherBuddy.AutoGather;
using GatherBuddy.AutoHookIntegration.Models;
using GatherBuddy.Classes;
using GatherBuddy.FishTimer;
using GatherBuddy.Plugin;

namespace GatherBuddy.AutoHookIntegration;

public class AutoHookService
{
	public static bool IsAutoHookAvailable()
	{
		return AutoHook.Enabled;
	}

	public static bool ExportPresetToAutoHook(string presetName, IEnumerable<Fish> fishList, ConfigPreset? gbrPreset = null, bool selectPreset = false)
	{
		if (!IsAutoHookAvailable())
		{
			GatherBuddy.Log.Error("[AutoHook Integration] AutoHook plugin is not available");
			return false;
		}
		bool isEnabled;
		try
		{
			List<AHCustomPresetConfig> list = AutoHookPresetBuilder.BuildPresetsFromFish(presetName, fishList, gbrPreset);
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(59, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[AutoHook Integration] Built ");
				builder.AppendFormatted(list.Count);
				builder.AppendLiteral(" preset(s), starting export...");
			}
			logger.Debug(builder);
			foreach (AHCustomPresetConfig item in list)
			{
				string text = AutoHookExporter.ExportPreset(item);
				log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(61, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("[AutoHook Integration] Export string for '");
					builder2.AppendFormatted(item.PresetName);
					builder2.AppendLiteral("' created, length: ");
					builder2.AppendFormatted(text?.Length ?? 0);
				}
				logger2.Debug(builder2);
				AutoHook.ImportAndSelectPreset?.Invoke(text);
			}
			if (selectPreset)
			{
				string presetName2 = list[0].PresetName;
				AutoHook.SetPreset?.Invoke(presetName2);
				log = GatherBuddy.Log;
				Logger logger3 = log;
				Logger.DebugInterpolatedStringHandler builder3 = new Logger.DebugInterpolatedStringHandler(41, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder3.AppendLiteral("[AutoHook Integration] Selected preset '");
					builder3.AppendFormatted(presetName2);
					builder3.AppendLiteral("'");
				}
				logger3.Debug(builder3);
			}
			if (list.Count > 1)
			{
				log = GatherBuddy.Log;
				Logger logger4 = log;
				Logger.InformationInterpolatedStringHandler builder4 = new Logger.InformationInterpolatedStringHandler(64, 3, log, out isEnabled);
				if (isEnabled)
				{
					builder4.AppendLiteral("[AutoHook Integration] Successfully exported ");
					builder4.AppendFormatted(list.Count);
					builder4.AppendLiteral(" presets: '");
					builder4.AppendFormatted(list[0].PresetName);
					builder4.AppendLiteral("' and '");
					builder4.AppendFormatted(list[1].PresetName);
					builder4.AppendLiteral("'");
				}
				logger4.Information(builder4);
			}
			else
			{
				log = GatherBuddy.Log;
				Logger logger5 = log;
				Logger.InformationInterpolatedStringHandler builder5 = new Logger.InformationInterpolatedStringHandler(66, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder5.AppendLiteral("[AutoHook Integration] Successfully exported preset '");
					builder5.AppendFormatted(list[0].PresetName);
					builder5.AppendLiteral("' to AutoHook");
				}
				logger5.Information(builder5);
			}
			isEnabled = true;
			return isEnabled;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger6 = log;
			bool isEnabled2;
			Logger.ErrorInterpolatedStringHandler builder6 = new Logger.ErrorInterpolatedStringHandler(48, 1, log, out isEnabled2);
			if (isEnabled2)
			{
				builder6.AppendLiteral("[AutoHook Integration] Failed to export preset: ");
				builder6.AppendFormatted(ex.Message);
			}
			logger6.Error(builder6);
			if (ex.InnerException != null)
			{
				log = GatherBuddy.Log;
				Logger logger7 = log;
				Logger.ErrorInterpolatedStringHandler builder7 = new Logger.ErrorInterpolatedStringHandler(40, 1, log, out isEnabled2);
				if (isEnabled2)
				{
					builder7.AppendLiteral("[AutoHook Integration] Inner exception: ");
					builder7.AppendFormatted(ex.InnerException.Message);
				}
				logger7.Error(builder7);
			}
			log = GatherBuddy.Log;
			Logger logger8 = log;
			Logger.ErrorInterpolatedStringHandler builder8 = new Logger.ErrorInterpolatedStringHandler(36, 1, log, out isEnabled2);
			if (isEnabled2)
			{
				builder8.AppendLiteral("[AutoHook Integration] Stack trace: ");
				builder8.AppendFormatted(ex.StackTrace);
			}
			logger8.Error(builder8);
			isEnabled = false;
			return isEnabled;
		}
	}

	public static bool ExportPresetFromRecords(string presetName, IEnumerable<FishRecord> records)
	{
		if (!IsAutoHookAvailable())
		{
			GatherBuddy.Log.Error("[AutoHook Integration] AutoHook plugin is not available");
			return false;
		}
		bool isEnabled;
		try
		{
			string obj = AutoHookExporter.ExportPreset(AutoHookPresetBuilder.BuildPresetFromRecords(presetName, records));
			AutoHook.ImportAndSelectPreset?.Invoke(obj);
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(79, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[AutoHook Integration] Successfully exported preset '");
				builder.AppendFormatted(presetName);
				builder.AppendLiteral("' to AutoHook from records");
			}
			logger.Information(builder);
			isEnabled = true;
			return isEnabled;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			bool isEnabled2;
			Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(61, 1, log, out isEnabled2);
			if (isEnabled2)
			{
				builder2.AppendLiteral("[AutoHook Integration] Failed to export preset from records: ");
				builder2.AppendFormatted(ex.Message);
			}
			logger2.Error(builder2);
			isEnabled = false;
			return isEnabled;
		}
	}

	public static string ExportPresetToClipboard(string presetName, IEnumerable<Fish> fishList, ConfigPreset? gbrPreset = null)
	{
		bool isEnabled;
		try
		{
			string result = AutoHookExporter.ExportPreset(AutoHookPresetBuilder.BuildPresetFromFish(presetName, fishList, gbrPreset));
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(51, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[AutoHook Integration] Preset '");
				builder.AppendFormatted(presetName);
				builder.AppendLiteral("' exported to string");
			}
			logger.Information(builder);
			return result;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(55, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[AutoHook Integration] Failed to create preset string: ");
				builder2.AppendFormatted(ex.Message);
			}
			logger2.Error(builder2);
			return string.Empty;
		}
	}

	public static string ExportPresetFromRecordsToClipboard(string presetName, IEnumerable<FishRecord> records)
	{
		bool isEnabled;
		try
		{
			string result = AutoHookExporter.ExportPreset(AutoHookPresetBuilder.BuildPresetFromRecords(presetName, records));
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(64, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[AutoHook Integration] Preset '");
				builder.AppendFormatted(presetName);
				builder.AppendLiteral("' exported from records to string");
			}
			logger.Information(builder);
			return result;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(68, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[AutoHook Integration] Failed to create preset string from records: ");
				builder2.AppendFormatted(ex.Message);
			}
			logger2.Error(builder2);
			return string.Empty;
		}
	}

	public static bool ExportSpearfishingPresetToAutoHook(string presetName, IEnumerable<Fish> fishList)
	{
		if (!IsAutoHookAvailable())
		{
			GatherBuddy.Log.Error("[AutoHook Integration] AutoHook plugin is not available");
			return false;
		}
		bool isEnabled;
		try
		{
			string obj = AutoHookSpearfishingExporter.ExportPreset(AutoHookSpearfishingPresetBuilder.BuildSpearfishingPreset(presetName, fishList));
			AutoHook.ImportAndSelectPreset?.Invoke(obj);
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(79, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[AutoHook Integration] Successfully exported spearfishing preset '");
				builder.AppendFormatted(presetName);
				builder.AppendLiteral("' to AutoHook");
			}
			logger.Information(builder);
			isEnabled = true;
			return isEnabled;
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			bool isEnabled2;
			Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(61, 1, log, out isEnabled2);
			if (isEnabled2)
			{
				builder2.AppendLiteral("[AutoHook Integration] Failed to export spearfishing preset: ");
				builder2.AppendFormatted(ex.Message);
			}
			logger2.Error(builder2);
			if (ex.InnerException != null)
			{
				log = GatherBuddy.Log;
				Logger logger3 = log;
				Logger.ErrorInterpolatedStringHandler builder3 = new Logger.ErrorInterpolatedStringHandler(40, 1, log, out isEnabled2);
				if (isEnabled2)
				{
					builder3.AppendLiteral("[AutoHook Integration] Inner exception: ");
					builder3.AppendFormatted(ex.InnerException.Message);
				}
				logger3.Error(builder3);
			}
			log = GatherBuddy.Log;
			Logger logger4 = log;
			Logger.ErrorInterpolatedStringHandler builder4 = new Logger.ErrorInterpolatedStringHandler(36, 1, log, out isEnabled2);
			if (isEnabled2)
			{
				builder4.AppendLiteral("[AutoHook Integration] Stack trace: ");
				builder4.AppendFormatted(ex.StackTrace);
			}
			logger4.Error(builder4);
			isEnabled = false;
			return isEnabled;
		}
	}
}
