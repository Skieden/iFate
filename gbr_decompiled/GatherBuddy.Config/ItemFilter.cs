using System;

namespace GatherBuddy.Config;

[Flags]
public enum ItemFilter
{
	NoItems = 0,
	Logging = 1,
	Harvesting = 2,
	Mining = 4,
	Quarrying = 8,
	Regular = 0x10,
	Ephemeral = 0x20,
	Unspoiled = 0x40,
	Legendary = 0x80,
	Clouded = 0x100000,
	ARealmReborn = 0x100,
	Heavensward = 0x200,
	Stormblood = 0x400,
	Shadowbringers = 0x800,
	Endwalker = 0x1000,
	Dawntrail = 0x2000,
	Available = 0x10000,
	Unavailable = 0x20000,
	All = 0x133FFF
}
