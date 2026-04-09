using Newtonsoft.Json;

namespace GatherBuddy.AutoHookIntegration.Models;

public class AHAutoPrizeCatch
{
	[JsonProperty("Enabled")]
	public bool Enabled { get; set; }

	[JsonProperty("UseWhenMoochIIOnCD")]
	public bool UseWhenMoochIIOnCD { get; set; }

	[JsonProperty("UseOnlyWithIdenticalCast")]
	public bool UseOnlyWithIdenticalCast { get; set; }

	[JsonProperty("UseOnlyWithActiveSlap")]
	public bool UseOnlyWithActiveSlap { get; set; }

	[JsonProperty("GpThreshold")]
	public int GpThreshold { get; set; }

	[JsonProperty("GpThresholdAbove")]
	public bool GpThresholdAbove { get; set; } = true;
}
