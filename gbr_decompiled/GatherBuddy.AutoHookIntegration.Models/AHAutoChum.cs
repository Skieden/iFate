using Newtonsoft.Json;

namespace GatherBuddy.AutoHookIntegration.Models;

public class AHAutoChum
{
	[JsonProperty("Enabled")]
	public bool Enabled { get; set; }

	[JsonProperty("GpThreshold")]
	public int GpThreshold { get; set; }

	[JsonProperty("GpThresholdAbove")]
	public bool GpThresholdAbove { get; set; } = true;
}
