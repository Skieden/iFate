using Newtonsoft.Json;

namespace GatherBuddy.AutoHookIntegration.Models;

public class AHAutoThaliaksFavor
{
	[JsonProperty("Enabled")]
	public bool Enabled { get; set; }

	[JsonProperty("ThaliaksFavorStacks")]
	public int ThaliaksFavorStacks { get; set; } = 3;

	[JsonProperty("ThaliaksFavorRecover")]
	public int ThaliaksFavorRecover { get; set; } = 150;

	[JsonProperty("UseWhenCordialCD")]
	public bool UseWhenCordialCD { get; set; }
}
