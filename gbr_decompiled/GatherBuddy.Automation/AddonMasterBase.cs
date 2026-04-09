using FFXIVClientStructs.FFXIV.Component.GUI;

namespace GatherBuddy.Automation;

public abstract class AddonMasterBase<T> where T : unmanaged
{
	public unsafe T* Addon { get; }

	public unsafe AtkUnitBase* Base => (AtkUnitBase*)Addon;

	protected unsafe AddonMasterBase(nint addon)
	{
		Addon = (T*)addon;
	}

	protected unsafe AddonMasterBase(void* addon)
	{
		Addon = (T*)addon;
	}

	protected unsafe bool ClickButtonIfEnabled(AtkComponentButton* button)
	{
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0036: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		//IL_004f: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_005b: Unknown result type (might be due to invalid IL or missing references)
		if (button == null)
		{
			return false;
		}
		if (((AtkComponentButton)button).IsEnabled && ((AtkResNode)(&((AtkComponentNode)((AtkComponentBase)(&((AtkComponentButton)button).AtkComponentBase)).OwnerNode).AtkResNode)).IsVisible())
		{
			AtkResNode atkResNode = ((AtkComponentNode)((AtkComponentBase)(&((AtkComponentButton)button).AtkComponentBase)).OwnerNode).AtkResNode;
			AtkEvent* ptr = atkResNode.AtkEventManager.Event;
			((AtkUnitBase)Base).ReceiveEvent(((AtkEventState)(&((AtkEvent)ptr).State)).EventType, (int)((AtkEvent)ptr).Param, atkResNode.AtkEventManager.Event, (AtkEventData*)null);
			return true;
		}
		return false;
	}

	protected unsafe AtkEvent CreateAtkEvent(byte flags = 0)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		return new AtkEvent
		{
			Listener = (AtkEventListener*)Base,
			Target = &((AtkStage)AtkStage.Instance()).AtkEventTarget,
			Param = 0u,
			NextEvent = null
		};
	}
}
