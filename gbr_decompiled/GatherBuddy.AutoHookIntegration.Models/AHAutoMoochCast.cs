using Newtonsoft.Json;

namespace GatherBuddy.AutoHookIntegration.Models;

public class AHAutoMoochCast
{
	[JsonProperty("Enabled")]
	public bool Enabled { get; set; }
}
