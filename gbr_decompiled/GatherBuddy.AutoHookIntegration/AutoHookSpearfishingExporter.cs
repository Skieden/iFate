using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using GatherBuddy.AutoHookIntegration.Models;
using Newtonsoft.Json;

namespace GatherBuddy.AutoHookIntegration;

public class AutoHookSpearfishingExporter
{
	private const string ExportPrefixSf = "AHSF1_";

	public static string ExportPreset(AHAutoGigConfig preset)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Expected O, but got Unknown
		string text = CompressString(JsonConvert.SerializeObject((object)preset, (Formatting)0, new JsonSerializerSettings
		{
			DefaultValueHandling = (DefaultValueHandling)1
		}));
		return "AHSF1_" + text;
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
