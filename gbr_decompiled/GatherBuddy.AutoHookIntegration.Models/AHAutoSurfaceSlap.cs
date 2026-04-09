using Newtonsoft.Json;

namespace GatherBuddy.AutoHookIntegration.Models;

public class AHAutoSurfaceSlap
{
	[JsonProperty("Enabled")]
	public bool Enabled { get; set; }

	[JsonProperty("GPThreshold")]
	public int GPThreshold { get; set; }

	[JsonProperty("GPThresholdAbove")]
	public bool GPThresholdAbove { get; set; }

	public AHAutoSurfaceSlap()
	{
		Enabled = false;
		GPThreshold = 200;
		GPThresholdAbove = true;
	}

	public AHAutoSurfaceSlap(bool enabled, int gpThreshold = 200, bool gpThresholdAbove = true)
	{
		Enabled = enabled;
		GPThreshold = gpThreshold;
		GPThresholdAbove = gpThresholdAbove;
	}
}
