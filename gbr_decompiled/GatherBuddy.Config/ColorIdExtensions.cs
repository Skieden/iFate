using System;

namespace GatherBuddy.Config;

public static class ColorIdExtensions
{
	public static (uint DefaultColor, string Name, string Description) Data(this ColorId color)
	{
		return color switch
		{
			ColorId.AvailableItem => (DefaultColor: 4280332320u, Name: "Interface Available Items", Description: "Items that are always or currently available."), 
			ColorId.UpcomingItem => (DefaultColor: 4280332448u, Name: "Interface Upcoming Items", Description: "Items that are not currently available."), 
			ColorId.DependentAvailableFish => (DefaultColor: 4294914096u, Name: "Interface Dependent Available Fish", Description: "Fish that are currently available based on their own conditions, but require intuition or mooches that have other requirements."), 
			ColorId.DependentUpcomingFish => (DefaultColor: 4288684192u, Name: "Interface Dependent Upcoming Fish", Description: "Fish that are not currently available based on their own conditions, but also require intuition or mooches that have other requirements."), 
			ColorId.DisabledText => (DefaultColor: 4284506208u, Name: "Interface Disabled Text", Description: "Text for disabled objects in selectors."), 
			ColorId.WarningBg => (DefaultColor: 2684354720u, Name: "Warning Background", Description: "The background color of warning badges in the user interface."), 
			ColorId.ChangedLocationBg => (DefaultColor: 2147520512u, Name: "Custom Location Data Background", Description: "The background of customly set aetherytes or coordinates for specific locations."), 
			ColorId.HighlightText => (DefaultColor: 4278231295u, Name: "Highlight Text", Description: "Color used to highlight text under specific circumstances."), 
			ColorId.AvailableBait => (DefaultColor: 4289782015u, Name: "Available Bait", Description: "Color used to highlight bait in the fish window if you carry the bait in your inventory."), 
			ColorId.CustomFishData => (DefaultColor: 4294967200u, Name: "Custom Fish Data", Description: "Color used to highlight fish with custom overriden data in the fish table."), 
			ColorId.FishTimerWeakTug => (DefaultColor: 2147524608u, Name: "Fish Timer Window Weak Tug", Description: "Fish that bite with a weak tug (!)."), 
			ColorId.FishTimerStrongTug => (DefaultColor: 2147524768u, Name: "Fish Timer Window Strong Tug", Description: "Fish that bite with a strong tug (!!)."), 
			ColorId.FishTimerLegendaryTugPrecision => (DefaultColor: 2147524736u, Name: "Fish Timer Window Legendary Tug (Precision Hookset)", Description: "Fish that bite with a legendary tug (!!!) and require Precision Hookset if in Patience."), 
			ColorId.FishTimerLegendaryTugPowerful => (DefaultColor: 2147516576u, Name: "Fish Timer Window Legendary Tug (Powerful Hookset)", Description: "Fish that bite with a legendary tug (!!!) and require Powerful Hookset if in Patience."), 
			ColorId.FishTimerWeakTugUncaught => (DefaultColor: 1073782784u, Name: "Fish Timer Window Weak Tug (Uncaught)", Description: "Fish that bite with a weak tug (!), but that were not caught with the current bait yet."), 
			ColorId.FishTimerStrongTugUncaught => (DefaultColor: 1073782944u, Name: "Fish Timer Window Strong Tug (Uncaught)", Description: "Fish that bite with a strong tug (!!), but that were not caught with the current bait yet."), 
			ColorId.FishTimerLegendaryTugPrecisionUncaught => (DefaultColor: 1073782912u, Name: "Fish Timer Window Legendary Tug (Precision Hookset, Uncaught)", Description: "Fish that bite with a legendary tug (!!!) and require Precision Hookset if in Patience, but that were not caught with the current bait yet."), 
			ColorId.FishTimerLegendaryTugPowerfulUncaught => (DefaultColor: 1073774752u, Name: "Fish Timer Window Legendary Tug (Powerful Hookset, Uncaught)", Description: "Fish that bite with a legendary tug (!!!) and require Powerful Hookset if in Patience, but that were not caught with the current bait yet."), 
			ColorId.FishTimerUnknown => (DefaultColor: 2151694400u, Name: "Fish Timer Window Unknown Tug", Description: "Fish that bite with an unknown tug."), 
			ColorId.FishTimerUnavailable => (DefaultColor: 2147483808u, Name: "Fish Timer Window Unavailable Fish", Description: "Fish that are currently unavailable due to their conditions."), 
			ColorId.FishTimerProgress => (DefaultColor: 4278190080u, Name: "Fish Timer Window Progress Bar", Description: "The straight line that indicates current time progress."), 
			ColorId.FishTimerMarkersBait => (DefaultColor: 4278190272u, Name: "Fish Timer Window Bite time Highlight Markers (Bait)", Description: "The two lines that indicate the beginning and end of the recorded bite window for a specific fish over your current bait."), 
			ColorId.FishTimerMarkersAll => (DefaultColor: 4292870144u, Name: "Fish Timer Window Bite time Highlight Markers (Overall)", Description: "The two lines that indicate the beginning and end of the recorded bite window for a specific fish over all baits."), 
			ColorId.FishTimerText => (DefaultColor: uint.MaxValue, Name: "Fish Timer Window Text", Description: "Text in the fish timer window."), 
			ColorId.FishTimerBackground => (DefaultColor: 2147483648u, Name: "Fish Timer Window Background", Description: "The background of the fish timer window."), 
			ColorId.FishTimerLureNoCatch => (DefaultColor: 4281335856u, Name: "Fish Timer Window Lure Dead Zone Hatching", Description: "Hatched block indicating time when fish may not be caught due to lure cooldown."), 
			ColorId.HeaderEorzeaTime => (DefaultColor: 4278222976u, Name: "Header Eorzea Time Background", Description: "The background of the Eorzea Time field in the main interface header."), 
			ColorId.HeaderNextHour => (DefaultColor: 4282400832u, Name: "Header Next Eorzea Hour Background", Description: "The background of the Time to Next Eorzea Hour field in the main interface header."), 
			ColorId.HeaderWeather => (DefaultColor: 4288716800u, Name: "Header Next Eorzea Background", Description: "The background of the Time to Next Weather field in the main interface header."), 
			ColorId.WeatherTabCurrent => (DefaultColor: 268500736u, Name: "Weather Tab Current Weather Column", Description: "The background color of the cells depicting the current weather in the weather tab."), 
			ColorId.WeatherTabLast => (DefaultColor: 268435711u, Name: "Weather Tab Last Weather Column", Description: "The background color of the cells depicting the last weather in the weather tab."), 
			ColorId.WeatherTabHeaderCurrent => (DefaultColor: 4278222848u, Name: "Weather Tab Current Weather Header", Description: "The background color of header cell depicting the starting time of the current weather in the weather tab."), 
			ColorId.WeatherTabHeaderLast => (DefaultColor: 4278190208u, Name: "Weather Tab Last Weather Header", Description: "The background color of header cell depicting the starting time of the last weather in the weather tab."), 
			ColorId.SpearfishHelperBackgroundFish => (DefaultColor: 1073741824u, Name: "Spearfish Helper Fish Background", Description: "The background color of each fish name overlayed onto the moving fish in the spearfish helper."), 
			ColorId.SpearfishHelperBackgroundList => (DefaultColor: 2147483648u, Name: "Spearfish Helper List Background", Description: "The background color of the list of available fish in the spearfish helper."), 
			ColorId.SpearfishHelperCenterLine => (DefaultColor: 4278190272u, Name: "Spearfish Helper Center Line", Description: "The color of the line straight up from the center of the spear."), 
			ColorId.SpearfishHelperTextFish => (DefaultColor: uint.MaxValue, Name: "Spearfish Helper Fish Text", Description: "The text color of each fish name overlayed onto the moving fish in the spearfish helper."), 
			ColorId.GatherWindowBackground => (DefaultColor: 2147483648u, Name: "Gather Window Background", Description: "The background of the gather window."), 
			ColorId.GatherWindowText => (DefaultColor: uint.MaxValue, Name: "Gather Window Text", Description: "Color of always available items in the gather window."), 
			ColorId.GatherWindowAvailable => (DefaultColor: 4280332320u, Name: "Gather Window Available Item", Description: "Color of currently but not always available items in the gather window."), 
			ColorId.GatherWindowUpcoming => (DefaultColor: 4280332448u, Name: "Gather Window Upcoming Item", Description: "Color of currently unavailable items in the gather window."), 
			_ => throw new ArgumentOutOfRangeException("color", color, null), 
		};
	}

	public static uint Value(this ColorId color)
	{
		if (!GatherBuddy.Config.Colors.TryGetValue(color, out var value))
		{
			return color.Data().DefaultColor;
		}
		return value;
	}
}
