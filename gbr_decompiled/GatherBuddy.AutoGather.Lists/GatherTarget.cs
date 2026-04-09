using GatherBuddy.Classes;
using GatherBuddy.Interfaces;
using GatherBuddy.Time;

namespace GatherBuddy.AutoGather.Lists;

public readonly record struct GatherTarget(IGatherable Item, ILocation Location, TimeInterval Time, uint Quantity)
{
	public GatheringNode? Node => Location as GatheringNode;

	public Gatherable? Gatherable => Item as Gatherable;

	public FishingSpot? FishingSpot => Location as FishingSpot;

	public Fish? Fish => Item as Fish;
}
