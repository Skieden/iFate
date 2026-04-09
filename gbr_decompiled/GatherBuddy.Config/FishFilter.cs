using System;

namespace GatherBuddy.Config;

[Flags]
public enum FishFilter
{
	NoFish = 0,
	OceanFish = 1,
	Spearfishing = 2,
	SmallFish = 4,
	BigFish = 8,
	AlreadyCaught = 0x10,
	Uncaught = 0x20,
	NotInLog = 0x40,
	TimeDependency = 0x100,
	WeatherDependency = 0x200,
	FishDependency = 0x400,
	NoDependency = 0x800,
	Available = 0x1000,
	Unavailable = 0x2000,
	Collectible = 0x4000,
	NotCollectible = 0x8000,
	All = 0xFF7F
}
