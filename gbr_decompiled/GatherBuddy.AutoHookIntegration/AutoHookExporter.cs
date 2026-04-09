using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using ElliLib.Log;
using GatherBuddy.AutoHookIntegration.Models;
using Newtonsoft.Json;

namespace GatherBuddy.AutoHookIntegration;

public static class AutoHookExporter
{
	private const string ExportPrefix = "AH4_";

	public static string ExportPreset(AHCustomPresetConfig preset)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0019: Expected O, but got Unknown
		string text = JsonConvert.SerializeObject((object)preset, new JsonSerializerSettings
		{
			DefaultValueHandling = (DefaultValueHandling)0,
			NullValueHandling = (NullValueHandling)1
		});
		bool isEnabled;
		if (preset.AutoCastsCfg?.CastPatience != null)
		{
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(79, 4, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[AutoHook Export] Before serialization - Patience: Enabled=");
				builder.AppendFormatted(preset.AutoCastsCfg.CastPatience.Enabled);
				builder.AppendLiteral(", Id=");
				builder.AppendFormatted(preset.AutoCastsCfg.CastPatience.Id);
				builder.AppendLiteral(", GP: ");
				builder.AppendFormatted(preset.AutoCastsCfg.CastPatience.GpThreshold);
				builder.AppendLiteral(" (Above=");
				builder.AppendFormatted(preset.AutoCastsCfg.CastPatience.GpThresholdAbove);
				builder.AppendLiteral(")");
			}
			logger.Debug(builder);
		}
		int num = text.IndexOf("\"AutoCastsCfg\"");
		if (num >= 0)
		{
			string t = text.Substring(num, Math.Min(500, text.Length - num));
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(40, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[AutoHook Export] AutoCastsCfg section:\n");
				builder2.AppendFormatted(t);
			}
			logger2.Debug(builder2);
		}
		string text2 = CompressString(text);
		return "AH4_" + text2;
	}

	private static string CompressString(string s)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(s);
		using MemoryStream memoryStream = new MemoryStream();
		using (GZipStream gZipStream = new GZipStream(memoryStream, CompressionMode.Compress))
		{
			gZipStream.Write(bytes, 0, bytes.Length);
		}
		return Convert.ToBase64String(memoryStream.ToArray());
	}
}
