using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using CSCore;
using CSCore.Codecs.WAV;
using CSCore.SoundOut;
using ElliLib.Log;

namespace GatherBuddy.AutoGather.Helpers;

public class SoundHelper
{
	private const string SoundResource = "GatherBuddy.CustomInfo.honk-sound.wav";

	public void StartHonkSoundTask(int repeatCount)
	{
		Task.Run(delegate
		{
			PlayHonkSound(repeatCount);
		});
	}

	private void PlayHonkSound(int repeatCount)
	{
		try
		{
			using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("GatherBuddy.CustomInfo.honk-sound.wav");
			if (stream == null)
			{
				throw new FileNotFoundException("Embedded resource GatherBuddy.CustomInfo.honk-sound.wav not found.");
			}
			using MemoryStream memoryStream = new MemoryStream();
			stream.CopyTo(memoryStream);
			byte[] buffer = memoryStream.ToArray();
			for (int i = 0; i < repeatCount; i++)
			{
				using MemoryStream stream2 = new MemoryStream(buffer);
				using ISampleSource sampleSource = new WaveFileReader(stream2).ToSampleSource().ToMono();
				using WasapiOut wasapiOut = new WasapiOut();
				wasapiOut.Initialize(sampleSource.ToWaveSource());
				wasapiOut.Volume = (float)GatherBuddy.Config.AutoGatherConfig.SoundPlaybackVolume / 100f;
				wasapiOut.Play();
				while (wasapiOut.PlaybackState == PlaybackState.Playing)
				{
					Task.Delay(10).Wait();
				}
				Task.Delay(200).Wait();
			}
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(19, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("Error during honk: ");
				builder.AppendFormatted(t);
			}
			log.Error(builder);
		}
	}

	private void PlaySound(Stream stream)
	{
	}
}
