using System;

namespace GatherBuddy.Config;

[Flags]
public enum JobFlags
{
	Logging = 1,
	Harvesting = 2,
	Mining = 4,
	Quarrying = 8,
	Fishing = 0x10,
	Spearfishing = 0x20
}
