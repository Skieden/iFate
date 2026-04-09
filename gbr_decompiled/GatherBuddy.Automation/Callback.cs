using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Component.GUI;
using InteropGenerator.Runtime;

namespace GatherBuddy.Automation;

public static class Callback
{
	private unsafe static delegate* unmanaged<AtkUnitBase*, uint, AtkValue*, bool, bool> _fireCallbackPtr;

	private unsafe static void Initialize()
	{
		if (_fireCallbackPtr == (delegate* unmanaged<AtkUnitBase*, uint, AtkValue*, bool, bool>)null)
		{
			_fireCallbackPtr = MemberFunctionPointers.FireCallback;
			GatherBuddy.Log.Debug("[Callback] Initialized using ClientStructs MemberFunctionPointers");
		}
	}

	public unsafe static void Fire(AtkUnitBase* unitBase, bool updateState, params object[] values)
	{
		//IL_0354: Unknown result type (might be due to invalid IL or missing references)
		//IL_035a: Invalid comparison between Unknown and I4
		//IL_0368: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fd: Unknown result type (might be due to invalid IL or missing references)
		//IL_0125: Unknown result type (might be due to invalid IL or missing references)
		//IL_0179: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c0: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c5: Unknown result type (might be due to invalid IL or missing references)
		//IL_014d: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c2: Unknown result type (might be due to invalid IL or missing references)
		//IL_01da: Unknown result type (might be due to invalid IL or missing references)
		//IL_01dc: Unknown result type (might be due to invalid IL or missing references)
		if (unitBase == null)
		{
			GatherBuddy.Log.Error("[Callback] Attempted to fire callback on null UnitBase");
			return;
		}
		if (_fireCallbackPtr == (delegate* unmanaged<AtkUnitBase*, uint, AtkValue*, bool, bool>)null)
		{
			Initialize();
		}
		AtkValue* ptr = (AtkValue*)Marshal.AllocHGlobal(values.Length * Unsafe.SizeOf<AtkValue>());
		if (ptr == null)
		{
			GatherBuddy.Log.Error("[Callback] Failed to allocate memory for AtkValues");
			return;
		}
		bool isEnabled;
		try
		{
			Logger log;
			for (int i = 0; i < values.Length; i++)
			{
				object obj = values[i];
				if (!(obj is uint uInt))
				{
					if (!(obj is int num))
					{
						if (!(obj is float num2))
						{
							if (!(obj is bool flag))
							{
								if (!(obj is string s))
								{
									if (!(obj is AtkValue val))
									{
										log = GatherBuddy.Log;
										Logger logger = log;
										Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(46, 1, log, out isEnabled);
										if (isEnabled)
										{
											builder.AppendLiteral("[Callback] Unable to convert type ");
											builder.AppendFormatted(obj?.GetType());
											builder.AppendLiteral(" to AtkValue");
										}
										logger.Error(builder);
										throw new ArgumentException($"Unable to convert type {obj?.GetType()} to AtkValue");
									}
									Unsafe.Write((byte*)ptr + (nint)i * (nint)Unsafe.SizeOf<AtkValue>(), val);
								}
								else
								{
									Unsafe.Write(&((AtkValue)((byte*)ptr + (nint)i * (nint)Unsafe.SizeOf<AtkValue>())).Type, (ValueType)8);
									byte[] bytes = Encoding.UTF8.GetBytes(s);
									nint num3 = Marshal.AllocHGlobal(bytes.Length + 1);
									Marshal.Copy(bytes, 0, num3, bytes.Length);
									Marshal.WriteByte(num3, bytes.Length, 0);
									Unsafe.Write(&((AtkValue)((byte*)ptr + (nint)i * (nint)Unsafe.SizeOf<AtkValue>())).String, CStringPointer.op_Implicit((byte*)num3));
								}
							}
							else
							{
								Unsafe.Write(&((AtkValue)((byte*)ptr + (nint)i * (nint)Unsafe.SizeOf<AtkValue>())).Type, (ValueType)2);
								((AtkValue)((byte*)ptr + (nint)i * (nint)Unsafe.SizeOf<AtkValue>())).Byte = (flag ? ((byte)1) : ((byte)0));
							}
						}
						else
						{
							Unsafe.Write(&((AtkValue)((byte*)ptr + (nint)i * (nint)Unsafe.SizeOf<AtkValue>())).Type, (ValueType)7);
							((AtkValue)((byte*)ptr + (nint)i * (nint)Unsafe.SizeOf<AtkValue>())).Float = num2;
						}
					}
					else
					{
						Unsafe.Write(&((AtkValue)((byte*)ptr + (nint)i * (nint)Unsafe.SizeOf<AtkValue>())).Type, (ValueType)3);
						((AtkValue)((byte*)ptr + (nint)i * (nint)Unsafe.SizeOf<AtkValue>())).Int = num;
					}
				}
				else
				{
					Unsafe.Write(&((AtkValue)((byte*)ptr + (nint)i * (nint)Unsafe.SizeOf<AtkValue>())).Type, (ValueType)5);
					((AtkValue)((byte*)ptr + (nint)i * (nint)Unsafe.SizeOf<AtkValue>())).UInt = uInt;
				}
			}
			string nameString = ((AtkUnitBase)unitBase).NameString;
			log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.VerboseInterpolatedStringHandler builder2 = new Logger.VerboseInterpolatedStringHandler(48, 3, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[Callback] Firing on ");
				builder2.AppendFormatted(nameString);
				builder2.AppendLiteral(", valueCount=");
				builder2.AppendFormatted(values.Length);
				builder2.AppendLiteral(", updateState=");
				builder2.AppendFormatted(updateState);
			}
			logger2.Verbose(builder2);
			_fireCallbackPtr(unitBase, (uint)values.Length, ptr, updateState);
		}
		catch (Exception ex)
		{
			Logger log = GatherBuddy.Log;
			Logger logger3 = log;
			Logger.ErrorInterpolatedStringHandler builder3 = new Logger.ErrorInterpolatedStringHandler(43, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder3.AppendLiteral("[Callback] Exception during callback fire: ");
				builder3.AppendFormatted(ex.Message);
			}
			logger3.Error(builder3);
		}
		finally
		{
			for (int j = 0; j < values.Length; j++)
			{
				if ((int)((AtkValue)((byte*)ptr + (nint)j * (nint)Unsafe.SizeOf<AtkValue>())).Type == 8)
				{
					Marshal.FreeHGlobal(new IntPtr(CStringPointer.op_Implicit(((AtkValue)((byte*)ptr + (nint)j * (nint)Unsafe.SizeOf<AtkValue>())).String)));
				}
			}
			Marshal.FreeHGlobal(new IntPtr(ptr));
		}
	}
}
