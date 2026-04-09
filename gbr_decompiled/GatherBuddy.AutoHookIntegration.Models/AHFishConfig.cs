using Newtonsoft.Json;

namespace GatherBuddy.AutoHookIntegration.Models;

public class AHFishConfig
{
	[JsonProperty("Enabled")]
	public bool Enabled { get; set; } = true;

	[JsonProperty("Fish")]
	public AHBaitFishClass Fish { get; set; }

	[JsonProperty("IdenticalCast")]
	public AHAutoIdenticalCast IdenticalCast { get; set; } = new AHAutoIdenticalCast();

	[JsonProperty("SurfaceSlap")]
	public AHAutoSurfaceSlap SurfaceSlap { get; set; } = new AHAutoSurfaceSlap();

	[JsonProperty("Mooch")]
	public AHAutoMooch Mooch { get; set; } = new AHAutoMooch();

	[JsonProperty("NeverMooch")]
	public bool NeverMooch { get; set; }

	public AHFishConfig(int fishId)
	{
		Fish = new AHBaitFishClass(fishId);
	}
}
