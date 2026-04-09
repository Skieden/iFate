using Newtonsoft.Json;

namespace GatherBuddy.AutoHookIntegration.Models;

public class AHAutoCollect
{
	[JsonProperty("Enabled")]
	public bool Enabled { get; set; }
}
