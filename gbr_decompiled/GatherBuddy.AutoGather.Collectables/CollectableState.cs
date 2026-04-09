namespace GatherBuddy.AutoGather.Collectables;

internal enum CollectableState
{
	Idle,
	CheckingInventory,
	MovingToShop,
	WaitingForArrival,
	WaitingForShopWindow,
	SelectingJob,
	SelectingItem,
	SubmittingItem,
	CheckingOvercapDialog,
	WaitingForSubmit,
	CheckingForMore,
	MovingToScripShop,
	WaitingForScripShopArrival,
	WaitingForScripShopWindow,
	SelectingScripShopPage,
	SelectingScripShopSubPage,
	SelectingScripShopItem,
	PurchasingScripShopItem,
	WaitingForPurchaseComplete,
	CheckingForMorePurchases,
	Completed,
	Error
}
