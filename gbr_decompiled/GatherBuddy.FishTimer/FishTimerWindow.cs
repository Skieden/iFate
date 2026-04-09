using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Game;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Statuses;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using ElliLib;
using ElliLib.Extensions;
using ElliLib.Raii;
using ElliLib.Text;
using ElliLib.Text.HelperObjects;
using GatherBuddy.Classes;
using GatherBuddy.Config;
using GatherBuddy.Enums;
using GatherBuddy.Gui;
using GatherBuddy.Models;
using GatherBuddy.SeFunctions;
using GatherBuddy.Time;
using Lumina.Excel.Sheets;

namespace GatherBuddy.FishTimer;

public class FishTimerWindow : Window, IDisposable
{
	private readonly struct FishCache
	{
		private readonly Interface.ExtendedFish _fish;

		private readonly string _textLine;

		private readonly ISharedImmediateTexture _icon;

		private readonly FishRecordTimes.Times _all;

		private readonly FishRecordTimes.Times _baitSpecific;

		private readonly ColorId _color;

		public readonly bool Uncaught;

		public readonly bool Unavailable;

		public readonly ulong SortOrder;

		public readonly TimeInterval NextUptime;

		private static ulong MakeSortOrder(ushort min, ushort max)
		{
			return ((ulong)min << 16) | max;
		}

		private static ColorId FromData(BiteType bite, HookSet hook, bool uncaught, bool unavailable)
		{
			if (unavailable)
			{
				return ColorId.FishTimerUnavailable;
			}
			switch (bite)
			{
			case BiteType.Weak:
				if (!uncaught)
				{
					return ColorId.FishTimerWeakTug;
				}
				return ColorId.FishTimerWeakTugUncaught;
			case BiteType.Strong:
				if (!uncaught)
				{
					return ColorId.FishTimerStrongTug;
				}
				return ColorId.FishTimerStrongTugUncaught;
			case BiteType.Legendary:
				if (!uncaught)
				{
					return (hook == HookSet.Precise) ? ColorId.FishTimerLegendaryTugPrecision : ColorId.FishTimerLegendaryTugPowerful;
				}
				return (hook == HookSet.Precise) ? ColorId.FishTimerLegendaryTugPrecisionUncaught : ColorId.FishTimerLegendaryTugPowerfulUncaught;
			default:
				return ColorId.FishTimerUnknown;
			}
		}

		public FishCache(FishRecorder recorder, Fish fish, FishingSpot spot)
		{
			//IL_01d1: Unknown result type (might be due to invalid IL or missing references)
			//IL_01d6: Unknown result type (might be due to invalid IL or missing references)
			//IL_01eb: Unknown result type (might be due to invalid IL or missing references)
			//IL_01f0: Unknown result type (might be due to invalid IL or missing references)
			//IL_025a: Unknown result type (might be due to invalid IL or missing references)
			_fish = Interface.ExtendedFishList.FirstOrDefault((Interface.ExtendedFish f) => f.Data == fish) ?? new Interface.ExtendedFish(fish);
			_all = new FishRecordTimes.Times();
			_baitSpecific = new FishRecordTimes.Times();
			Uncaught = true;
			if (recorder.Times.TryGetValue(fish.ItemId, out FishRecordTimes value))
			{
				_all = value.All;
				if (value.Data.TryGetValue(recorder.Record.BaitId, out var value2))
				{
					_baitSpecific = value2;
					Uncaught = false;
				}
			}
			Effects flags = recorder.Record.Flags;
			if (flags.HasFlag(Effects.Chum))
			{
				SortOrder = MakeSortOrder(Math.Min(_all.MinChum, _baitSpecific.MinChum), Math.Max(_all.MaxChum, _baitSpecific.MaxChum));
				_baitSpecific.Max = _baitSpecific.MaxChum;
				_baitSpecific.Min = _baitSpecific.MinChum;
				_all.Max = _all.MaxChum;
				_all.Min = _all.MinChum;
			}
			else
			{
				SortOrder = MakeSortOrder(Math.Min(_all.Min, _baitSpecific.Min), Math.Max(_all.Max, _baitSpecific.Max));
			}
			if (Uncaught)
			{
				SortOrder |= 8589934592uL;
			}
			ITextureProvider textureProvider = Icons.DefaultStorage.TextureProvider;
			Item itemData = fish.ItemData;
			GameIconLookup val = new GameIconLookup((uint)((Item)(ref itemData)).Icon, false, true, (ClientLanguage?)null);
			_icon = textureProvider.GetFromGameIcon(ref val);
			Unavailable = false;
			if (fish.Predators.Length != 0 && !recorder.Record.Flags.HasFlag(Effects.Intuition))
			{
				Unavailable = true;
				SortOrder = ulong.MaxValue;
			}
			NextUptime = TimeInterval.Always;
			_textLine = fish.Name[GatherBuddy.Language];
			TimeInterval timeInterval = GatherBuddy.UptimeManager.NextUptime(fish, spot.Territory, GatherBuddy.Time.ServerTime);
			if (GatherBuddy.Config.ShowFishTimerUptimes && timeInterval != TimeInterval.Invalid && timeInterval != TimeInterval.Never)
			{
				NextUptime = timeInterval;
			}
			bool flag = fish.FishRestrictions.HasFlag(FishRestrictions.Weather) && !fish.OceanFish;
			if (GatherBuddy.Time.ServerTime < timeInterval.Start && (!flags.HasFlag(Effects.FishEyes) || fish.IsLegendary || flag || (int)fish.Patch < 600))
			{
				Unavailable = true;
			}
			if (fish.Snagging == Snagging.Required && !flags.HasFlag(Effects.Snagging))
			{
				Unavailable = true;
			}
			if (Unavailable)
			{
				SortOrder = ulong.MaxValue;
			}
			_color = FromData(fish.BiteType, fish.HookSet, Uncaught, Unavailable);
		}

		private void DrawMarkers(ImDrawListPtr ptr, Vector2 pos, float height, float size)
		{
			//IL_001b: Unknown result type (might be due to invalid IL or missing references)
			//IL_001c: Unknown result type (might be due to invalid IL or missing references)
			float difference = 2f * ImGuiHelpers.GlobalScale;
			float difference2 = 2f * difference;
			float num = size * (float)(int)_baitSpecific.Min / (float)(int)GatherBuddy.Config.FishTimerScale;
			float num2 = size * (float)(int)_baitSpecific.Max / (float)(int)GatherBuddy.Config.FishTimerScale;
			float num3 = size * (float)(int)_all.Min / (float)(int)GatherBuddy.Config.FishTimerScale;
			float num4 = size * (float)(int)_all.Max / (float)(int)GatherBuddy.Config.FishTimerScale;
			if (Math.Abs(num - num3) < difference2)
			{
				num3 = -1f;
			}
			if (Math.Abs(num4 - num2) < difference2)
			{
				num4 = -1f;
			}
			if (Math.Abs(num2 - num) < difference2)
			{
				num -= difference;
				num2 += difference;
			}
			float num5 = ((num2 < 0f || num2 > size - difference2) ? size : num2);
			float num6 = ((num < 0f || num > size - difference2) ? 0f : num);
			if (num6 > 0f || num5 < size)
			{
				Vector2 vector = new Vector2(pos.X + num6, pos.Y);
				Vector2 vector2 = new Vector2(pos.X + num5, pos.Y + height);
				((ImDrawListPtr)(ref ptr)).AddRectFilled(vector, vector2, 1073741824u, 0f, (ImDrawFlags)0);
			}
			DrawLine(num, ColorId.FishTimerMarkersBait.Value());
			DrawLine(num2, ColorId.FishTimerMarkersBait.Value());
			DrawLine(num3, ColorId.FishTimerMarkersAll.Value());
			DrawLine(num4, ColorId.FishTimerMarkersAll.Value());
			void DrawLine(float offset, uint color)
			{
				if (!(offset < difference2) && !(offset > size - difference2))
				{
					Vector2 vector3 = new Vector2(pos.X + offset, pos.Y);
					Vector2 vector4 = new Vector2(vector3.X, vector3.Y + height);
					((ImDrawListPtr)(ref ptr)).AddLine(vector3, vector4, color, difference);
				}
			}
		}

		public void DrawBackground(FishTimerWindow window, int i)
		{
			//IL_0000: Unknown result type (might be due to invalid IL or missing references)
			//IL_0005: Unknown result type (might be due to invalid IL or missing references)
			//IL_003f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0044: Unknown result type (might be due to invalid IL or missing references)
			//IL_0093: Unknown result type (might be due to invalid IL or missing references)
			ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
			Vector2 vector = window._windowPos + ImGui.GetCursorPos();
			vector.Y += (float)i * ImGui.GetFrameHeightWithSpacing();
			Vector2 windowSize = window._windowSize;
			windowSize.Y = ImGui.GetFrameHeight();
			Vector2 vector2 = windowSize;
			ImDrawListPtr windowDrawList2 = ImGui.GetWindowDrawList();
			((ImDrawListPtr)(ref windowDrawList2)).AddRectFilled(vector, vector + vector2, _color.Value(), 0f, (ImDrawFlags)0);
			vector.X += window._iconSize.X;
			vector2.X -= window._iconSize.X;
			DrawMarkers(windowDrawList, vector, vector2.Y, vector2.X);
		}

		public void Draw(FishTimerWindow window)
		{
			//IL_00cc: Unknown result type (might be due to invalid IL or missing references)
			//IL_07e6: Unknown result type (might be due to invalid IL or missing references)
			//IL_02da: Unknown result type (might be due to invalid IL or missing references)
			//IL_07b7: Unknown result type (might be due to invalid IL or missing references)
			float num = 5f * ImGuiHelpers.GlobalScale;
			string text = ((NextUptime == TimeInterval.Always) ? null : ((NextUptime.Start > GatherBuddy.Time.ServerTime) ? TimeInterval.DurationString(NextUptime.Start, GatherBuddy.Time.ServerTime, shortString: true) : ((NextUptime.End < GatherBuddy.Time.ServerTime) ? "(ended)" : TimeInterval.DurationString(NextUptime.End, GatherBuddy.Time.ServerTime, shortString: true))));
			float num2 = ((text == null) ? 0f : ImUtf8.CalcTextSize(text.AsSpan()).X);
			IDalamudTextureWrap val = default(IDalamudTextureWrap);
			Exception ex = default(Exception);
			if (_icon.TryGetWrap(ref val, ref ex))
			{
				ImGui.Image(val.Handle, window._iconSize);
			}
			else
			{
				ImGui.Dummy(window._iconSize);
			}
			bool flag = ImGui.IsItemHovered();
			ImGui.SameLine(window._iconSize.X + num);
			using (ImRaii.PushColor((ImGuiCol)0, ColorId.FishTimerText.Value()))
			{
				Vector2 cursorScreenPos = ImGui.GetCursorScreenPos();
				Vector2 maximum = cursorScreenPos + ImGui.GetContentRegionAvail();
				bool flag2 = _fish.Collectible && GatherBuddy.Config.ShowCollectableHints;
				bool flag3 = _fish.MultiHookLower > 1 && GatherBuddy.Config.ShowMultiHookHints;
				if (flag2)
				{
					maximum.X -= window._iconSize.X;
				}
				if (flag3)
				{
					maximum.X -= window._iconSize.X;
				}
				if (num2 > 0f)
				{
					maximum.X -= num2 + window._originalSpacing.X + num;
				}
				using (ImUtf8.PushClipRect(cursorScreenPos, maximum))
				{
					ImUtf8.TextFrameAligned(_textLine.AsSpan());
				}
				if (flag | ImGui.IsItemHovered())
				{
					window._style.Push((ImGuiStyleVar)13, window._originalSpacing);
					_fish.SetTooltip(window._spot?.Territory ?? Territory.Invalid, ImGuiHelpers.ScaledVector2(40f, 40f), ImGuiHelpers.ScaledVector2(20f, 20f), ImGuiHelpers.ScaledVector2(30f, 30f), printName: true);
					window._style.Pop();
				}
				if (flag3)
				{
					ImGui.SameLine(window._windowSize.X - window._iconSize.X);
					object obj = _fish.MultiHookLower switch
					{
						2 => DoubleHookIcon, 
						3 => TripleHookIcon, 
						4 => QuadHookIcon, 
						_ => null, 
					};
					IDalamudTextureWrap val2 = default(IDalamudTextureWrap);
					if (obj != null && ((ISharedImmediateTexture)obj).TryGetWrap(ref val2, ref ex))
					{
						ImGui.Image(val2.Handle, window._iconSize);
						if (ImGui.IsItemHovered())
						{
							using (ImRaii.Tooltip())
							{
								window._style.Push((ImGuiStyleVar)13, window._originalSpacing);
								bool shouldAppend;
								if (_fish.MutliHookUpper == _fish.MultiHookLower)
								{
									Utf8StringHandler<TextStringHandlerBuffer> text2 = new Utf8StringHandler<TextStringHandlerBuffer>(21, 2, out shouldAppend);
									if (shouldAppend && text2.AppendLiteral("Double Hook for ") && text2.AppendFormatted(_fish.MultiHookLower) && text2.AppendLiteral(" fish"))
									{
										text2.AppendFormatted((_fish.Points > 0) ? $" worth {_fish.Points * _fish.MultiHookLower} points" : "");
									}
									else
										_ = 0;
									ImUtf8.Text(ref text2);
									Utf8StringHandler<TextStringHandlerBuffer> text3 = new Utf8StringHandler<TextStringHandlerBuffer>(21, 2, out shouldAppend);
									if (shouldAppend && text3.AppendLiteral("Triple Hook for ") && text3.AppendFormatted(2 * _fish.MultiHookLower - 1) && text3.AppendLiteral(" fish"))
									{
										text3.AppendFormatted((_fish.Points > 0) ? $" worth {_fish.Points * (2 * _fish.MultiHookLower - 1)} points" : "");
									}
									else
										_ = 0;
									ImUtf8.Text(ref text3);
								}
								else
								{
									Utf8StringHandler<TextStringHandlerBuffer> text4 = new Utf8StringHandler<TextStringHandlerBuffer>(22, 3, out shouldAppend);
									if (shouldAppend && text4.AppendLiteral("Double Hook for ") && text4.AppendFormatted(_fish.MultiHookLower) && text4.AppendLiteral("-") && text4.AppendFormatted(_fish.MutliHookUpper) && text4.AppendLiteral(" fish"))
									{
										text4.AppendFormatted((_fish.Points > 0) ? $" worth between {_fish.Points * _fish.MultiHookLower} and {_fish.Points * _fish.MutliHookUpper} points" : "");
									}
									else
										_ = 0;
									ImUtf8.Text(ref text4);
									Utf8StringHandler<TextStringHandlerBuffer> text5 = new Utf8StringHandler<TextStringHandlerBuffer>(22, 3, out shouldAppend);
									if (shouldAppend && text5.AppendLiteral("Triple Hook for ") && text5.AppendFormatted(2 * _fish.MultiHookLower - 1) && text5.AppendLiteral("-") && text5.AppendFormatted(2 * _fish.MutliHookUpper - 1) && text5.AppendLiteral(" fish"))
									{
										text5.AppendFormatted((_fish.Points > 0) ? $" worth between {_fish.Points * (2 * _fish.MultiHookLower - 1)} and {_fish.Points * (2 * _fish.MutliHookUpper - 1)} points" : "");
									}
									else
										_ = 0;
									ImUtf8.Text(ref text5);
								}
								window._style.Pop();
							}
						}
					}
					else
					{
						ImGui.Dummy(window._iconSize);
					}
				}
				if (flag2)
				{
					IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
					Vector4 vector = ((((localPlayer != null) ? new bool?(((IEnumerable<IStatus>)((IBattleChara)localPlayer).StatusList).Any((IStatus s) => s.StatusId == 805)) : ((bool?)null)) ?? false) ? Vector4.One : new Vector4(0.75f, 0.75f, 0.75f, 0.5f));
					ImGui.SameLine(window._windowSize.X - window._iconSize.X - (flag3 ? window._iconSize.X : 0f));
					IDalamudTextureWrap val3 = default(IDalamudTextureWrap);
					if (CollectableIcon.TryGetWrap(ref val3, ref ex))
					{
						ImGui.Image(val3.Handle, window._iconSize, Vector2.Zero, Vector2.One, vector);
					}
					else
					{
						ImGui.Dummy(window._iconSize);
					}
				}
				if (text != null)
				{
					float num3 = ImGui.CalcTextSize(ImU8String.op_Implicit(text), false, -1f).X + (flag2 ? window._iconSize.X : 0f) + (flag3 ? window._iconSize.X : 0f);
					ImGui.SameLine(window._windowSize.X - num3 - num);
					ImUtf8.TextFrameAligned(text.AsSpan());
				}
			}
		}
	}

	private const ImGuiWindowFlags EditFlags = (ImGuiWindowFlags)4257;

	private const ImGuiWindowFlags NormalFlags = (ImGuiWindowFlags)528559;

	private FishingSpot? _spot;

	private FishCache[] _availableFish = Array.Empty<FishCache>();

	private TimeStamp _nextUptimeChange = TimeStamp.MaxValue;

	private readonly FishRecorder _recorder;

	private readonly int _maxNumLines = GatherBuddy.GameData.FishingSpots.Values.Where((FishingSpot f) => !f.Spearfishing).Max((FishingSpot f) => f.Items.Length);

	private readonly ImRaii.Style _style = new ImRaii.Style();

	private float _lineHeight;

	private Vector2 _iconSize = Vector2.Zero;

	private Vector2 _originalSpacing = Vector2.Zero;

	private Vector2 _itemSpacing = Vector2.Zero;

	private Vector2 _windowPos = Vector2.Zero;

	private Vector2 _windowSize = Vector2.Zero;

	private float _textMargin = 5f * ImGuiHelpers.GlobalScale;

	private float _textLines;

	private float _maxListHeight;

	private float _listHeight;

	private int _milliseconds;

	private int _lureTime = int.MinValue;

	private string? _spotName;

	public static readonly ISharedImmediateTexture CollectableIcon;

	public static readonly ISharedImmediateTexture DoubleHookIcon;

	public static readonly ISharedImmediateTexture TripleHookIcon;

	public static readonly ISharedImmediateTexture QuadHookIcon;

	private static float Rounding => 4f * ImGuiHelpers.GlobalScale;

	public FishTimerWindow(FishRecorder recorder)
		: base("##FishingTimer")
	{
		_recorder = recorder;
		((Window)this).IsOpen = GatherBuddy.Config.ShowFishTimer;
		((Window)this).Namespace = "FishingTimer";
		((Window)this).RespectCloseHotkey = false;
		_recorder.UsedLure += OnLure;
	}

	public void Dispose()
	{
		_recorder.UsedLure -= OnLure;
	}

	private void OnLure()
	{
		_lureTime = _milliseconds;
		UpdateFish();
	}

	private void DrawEditModeTimer()
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Unknown result type (might be due to invalid IL or missing references)
		//IL_004a: Unknown result type (might be due to invalid IL or missing references)
		ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
		((ImDrawListPtr)(ref windowDrawList)).AddRectFilled(_windowPos + _textLines * Vector2.UnitY, _windowPos + _windowSize, ColorId.FishTimerBackground.Value(), Rounding);
		windowDrawList = ImGui.GetWindowDrawList();
		((ImDrawListPtr)(ref windowDrawList)).AddRect(_windowPos, _windowPos + _windowSize, ColorId.FishTimerMarkersAll.Value(), Rounding);
		ImGui.SetCursorPosY((_windowSize.Y - 6f * ImGui.GetTextLineHeightWithSpacing()) / 2f);
		DrawCenteredText(_windowSize.X, "FISH");
		ImGui.SetCursorPosY((_windowSize.Y - 4f * ImGui.GetTextLineHeightWithSpacing()) / 2f);
		DrawCenteredText(_windowSize.X, "TIMER");
		DrawCenteredText(_windowSize.X, "\nDisable \"Edit Fish Timer\"");
		DrawCenteredText(_windowSize.X, "in /gatherbuddy -> Config");
		DrawCenteredText(_windowSize.X, "-> Interface -> Fish Timer Window");
		DrawCenteredText(_windowSize.X, "to enable actual functionality");
		DrawCenteredText(_windowSize.X, "and hide this when not fishing.");
		static void DrawCenteredText(float xSize, string text)
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0026: Unknown result type (might be due to invalid IL or missing references)
			float x = ImGui.CalcTextSize(ImU8String.op_Implicit(text), false, -1f).X;
			ImGui.SetCursorPosX((xSize - x) / 2f);
			ImGui.Text(ImU8String.op_Implicit(text));
		}
	}

	private void DrawProgressLine()
	{
		//IL_0099: Unknown result type (might be due to invalid IL or missing references)
		//IL_009e: Unknown result type (might be due to invalid IL or missing references)
		if (_milliseconds != 0)
		{
			float x = _windowPos.X + _iconSize.X + 2f + (_windowSize.X - _iconSize.X) * (float)_milliseconds / (float)(int)GatherBuddy.Config.FishTimerScale;
			Vector2 vector = new Vector2(x, _windowPos.Y + _textLines - 1f);
			Vector2 vector2 = new Vector2(x, _windowPos.Y + _listHeight - 2f * ImGuiHelpers.GlobalScale);
			ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
			((ImDrawListPtr)(ref windowDrawList)).AddLine(vector, vector2, ColorId.FishTimerProgress.Value(), 3f * ImGuiHelpers.GlobalScale);
		}
	}

	private void DrawSecondLines()
	{
		//IL_0062: Unknown result type (might be due to invalid IL or missing references)
		//IL_0067: Unknown result type (might be due to invalid IL or missing references)
		//IL_0160: Unknown result type (might be due to invalid IL or missing references)
		//IL_0174: Unknown result type (might be due to invalid IL or missing references)
		if (GatherBuddy.Config.ShowSecondIntervals != 0)
		{
			float num = (_windowSize.X - _iconSize.X) / (float)(GatherBuddy.Config.ShowSecondIntervals + 1);
			Vector2 windowPos = _windowPos;
			windowPos.X = _windowPos.X + _iconSize.X + 2f;
			Vector2 vector = windowPos;
			ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
			int num2 = GatherBuddy.Config.FishTimerScale / (GatherBuddy.Config.ShowSecondIntervals + 1);
			Vector2 vector2 = Vector2.UnitX * ImGuiHelpers.GlobalScale;
			for (byte b = 1; b <= GatherBuddy.Config.ShowSecondIntervals; b++)
			{
				Vector2 vector3 = vector + new Vector2(num * (float)(int)b, _textLines - 1f);
				windowPos = vector3;
				windowPos.Y = vector.Y + _listHeight - 2f * ImGuiHelpers.GlobalScale;
				Vector2 vector4 = windowPos;
				((ImDrawListPtr)(ref windowDrawList)).AddLine(vector3 - vector2, vector4 - vector2, 2147483648u, ImGuiHelpers.GlobalScale);
				((ImDrawListPtr)(ref windowDrawList)).AddLine(vector3, vector4, uint.MaxValue, ImGuiHelpers.GlobalScale);
				((ImDrawListPtr)(ref windowDrawList)).AddLine(vector3 + vector2, vector4 + vector2, 2147483648u, ImGuiHelpers.GlobalScale);
				string text = Math.Round((double)(int)b * (double)num2 / 1000.0, GatherBuddy.Config.SecondIntervalsRounding).ToString();
				ImDrawListPtr windowDrawList2 = ImGui.GetWindowDrawList();
				windowPos = vector4;
				windowPos.X = vector4.X - ImGui.CalcTextSize(ImU8String.op_Implicit(text), false, -1f).X / 2f;
				ImGuiUtil.TextShadowed(windowDrawList2, windowPos, text, uint.MaxValue, 2147483648u, 1);
			}
		}
	}

	private void DrawTextHeader(string bait, string spot, int milliseconds)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		//IL_00aa: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_0107: Unknown result type (might be due to invalid IL or missing references)
		//IL_012a: Unknown result type (might be due to invalid IL or missing references)
		ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
		((ImDrawListPtr)(ref windowDrawList)).AddRectFilled(_windowPos, _windowPos + new Vector2(_windowSize.X, _textLines), ColorId.FishTimerBackground.Value(), 4f * ImGuiHelpers.GlobalScale);
		ImGui.SetCursorPosX(_textMargin);
		ImGui.TextUnformatted(ImU8String.op_Implicit(bait));
		Interface.CreateContextMenu(_recorder.Record.Bait);
		ImGui.SetCursorPosX(_textMargin);
		ImGui.TextUnformatted(ImU8String.op_Implicit(spot));
		Interface.CreateContextMenu(_spot);
		switch (milliseconds)
		{
		case 0:
			break;
		case -1:
			ImGui.SameLine(_windowSize.X - ImGui.CalcTextSize(ImU8String.op_Implicit("Elapsed Time"), false, -1f).X - _textMargin);
			ImGui.Text(ImU8String.op_Implicit("Elapsed Time"));
			break;
		default:
		{
			string text = ((double)_milliseconds / 1000.0).ToString("00.0");
			ImGui.SameLine(_windowSize.X - ImGui.CalcTextSize(ImU8String.op_Implicit(text), false, -1f).X - _textMargin);
			ImGui.Text(ImU8String.op_Implicit(text));
			break;
		}
		}
	}

	private string EllipsifyString(ReadOnlySpan<char> text, float maxWidth)
	{
		if (ImUtf8.CalcTextSize(text).X < maxWidth)
		{
			return new string(text);
		}
		maxWidth -= ImUtf8.CalcTextSize("...".AsSpan()).X;
		int num = Math.Max(text.Length - 3, 0);
		while (num-- > 0)
		{
			if (ImUtf8.CalcTextSize(text, hideTextAfterDashes: false, num).X < maxWidth)
			{
				return $"{text.Slice(0, num)}...";
			}
		}
		return "";
	}

	private string GetSpotText(FishingSpot? spot)
	{
		//IL_0060: Unknown result type (might be due to invalid IL or missing references)
		if (spot == null)
		{
			return "Unknown";
		}
		ReadOnlySpan<char> readOnlySpan = spot.Name.AsSpan();
		if (readOnlySpan.EndsWith(')') && readOnlySpan.Length > 8)
		{
			if (readOnlySpan[readOnlySpan.Length - 7] == '(')
			{
				readOnlySpan = readOnlySpan.Slice(0, readOnlySpan.Length - 8);
			}
		}
		float maxWidth = _windowSize.X - ImGui.CalcTextSize(ImU8String.op_Implicit("100.0"), false, -1f).X - 2f * _textMargin;
		return EllipsifyString(readOnlySpan, maxWidth);
	}

	private void SetSpot(FishingSpot? spot)
	{
		int num = (int)_recorder.Timer.ElapsedMilliseconds;
		if (_spot != spot)
		{
			_spot = spot;
			_spotName = null;
			UpdateFish();
			_lureTime = int.MinValue;
		}
		else
		{
			bool flag = num < _milliseconds;
			if (!flag)
			{
				FishingState fishingState = GatherBuddy.EventFramework.FishingState;
				bool flag2 = ((fishingState == FishingState.None || fishingState == FishingState.PoleReady) ? true : false);
				flag = flag2 && GatherBuddy.Time.ServerTime >= _nextUptimeChange;
			}
			if (flag)
			{
				UpdateFish();
				_lureTime = int.MinValue;
			}
		}
		_milliseconds = ((spot != null) ? num : 0);
	}

	private void UpdateFish()
	{
		if (_spot == null)
		{
			_availableFish = Array.Empty<FishCache>();
			return;
		}
		IEnumerable<FishCache> source = _spot.Items.Select((Fish f) => new FishCache(_recorder, f, _spot));
		if (GatherBuddy.Config.HideUnavailableFish)
		{
			source = source.Where((FishCache f) => !f.Unavailable);
		}
		if (GatherBuddy.Config.HideUncaughtFish)
		{
			source = source.Where((FishCache f) => !f.Uncaught);
		}
		_availableFish = source.OrderBy((FishCache f) => f.SortOrder).ToArray();
		TimeStamp currentTime = GatherBuddy.Time.ServerTime;
		_nextUptimeChange = _availableFish.Min((FishCache f) => (!(f.NextUptime.Start < currentTime)) ? f.NextUptime.Start : f.NextUptime.End);
	}

	public override void PreOpenCheck()
	{
		((Window)this).IsOpen = GatherBuddy.Config.ShowFishTimer;
	}

	public override void PreDraw()
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_014b: Unknown result type (might be due to invalid IL or missing references)
		//IL_018e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0198: Unknown result type (might be due to invalid IL or missing references)
		ImGuiStylePtr style = ImGui.GetStyle();
		_originalSpacing = ((ImGuiStylePtr)(ref style)).ItemSpacing;
		_itemSpacing = new Vector2(0f, ImGuiHelpers.GlobalScale);
		_style.Push((ImGuiStyleVar)13, _itemSpacing);
		_style.Push((ImGuiStyleVar)1, Vector2.Zero);
		_lineHeight = ImGui.GetFrameHeight();
		_iconSize = new Vector2(_lineHeight);
		_textMargin = 5f * ImGuiHelpers.GlobalScale;
		_textLines = 2f * ImGui.GetTextLineHeightWithSpacing() + ImGuiHelpers.GlobalScale;
		_maxListHeight = (float)_maxNumLines * (_lineHeight + _itemSpacing.Y) + _textLines + ((GatherBuddy.Config.ShowSecondIntervals > 0) ? (1.1f * ImGui.GetTextLineHeightWithSpacing()) : 0f);
		_listHeight = (float)_availableFish.Length * (_lineHeight + _itemSpacing.Y) + _textLines;
		WindowSizeConstraints value = default(WindowSizeConstraints);
		((WindowSizeConstraints)(ref value))._002Ector();
		((WindowSizeConstraints)(ref value)).MinimumSize = new Vector2(225f, _maxListHeight / ImGuiHelpers.GlobalScale);
		((WindowSizeConstraints)(ref value)).MaximumSize = new Vector2(2000f, _maxListHeight / ImGuiHelpers.GlobalScale);
		((Window)this).SizeConstraints = value;
		((Window)this).Flags = (ImGuiWindowFlags)(GatherBuddy.Config.FishTimerEdit ? 4257 : 528559);
		if (!GatherBuddy.Config.FishTimerEdit && GatherBuddy.Config.FishTimerClickthrough)
		{
			((Window)this).Flags = (ImGuiWindowFlags)(((Window)this).Flags | 0x200);
		}
	}

	public override void PostDraw()
	{
		_style.Dispose();
	}

	public override bool DrawConditions()
	{
		if (GatherBuddy.Config.FishTimerEdit)
		{
			return true;
		}
		if (GatherBuddy.EventFramework.FishingState == FishingState.None)
		{
			SetSpot(null);
			return false;
		}
		SetSpot(_recorder.Record.FishingSpot);
		return true;
	}

	public override void Draw()
	{
		_style.Pop();
		_windowPos = ImGui.GetWindowPos();
		_windowSize = new Vector2(ImGui.GetWindowSize().X, _maxListHeight);
		if (GatherBuddy.Config.FishTimerEdit)
		{
			DrawTextHeader("Bait", "Place", -1);
			DrawEditModeTimer();
		}
		else
		{
			if (_spotName == null)
			{
				_spotName = GetSpotText(_spot);
			}
			string text = " (M)";
			if (GatherBuddy.GameData.Bait.ContainsKey(_recorder.Record.BaitId))
			{
				int num = CurrentBait.HasItem(_recorder.Record.Bait.Id);
				text = ((num > 999) ? " (>1k)" : $" ({num})");
			}
			DrawTextHeader(_recorder.Record.Bait.Name + text, _spotName, _milliseconds);
			DrawSecondLines();
			foreach (var (fishCache, i) in _availableFish.WithIndex())
			{
				fishCache.DrawBackground(this, i);
			}
			DrawLureBox();
			FishCache[] availableFish = _availableFish;
			foreach (FishCache fishCache2 in availableFish)
			{
				fishCache2.Draw(this);
			}
			DrawProgressLine();
		}
		_style.Push((ImGuiStyleVar)1, Vector2.Zero);
	}

	private static void DrawHatchedRect(Vector2 from, Vector2 to, float thickness)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
		((ImDrawListPtr)(ref windowDrawList)).AddRectFilled(from, to, 2147483648u);
		((ImDrawListPtr)(ref windowDrawList)).PushClipRect(from, to);
		float num = to.Y - from.Y;
		float num2 = to.X - from.X;
		int num3 = (int)((num + num2) / thickness);
		float num4 = thickness / 2f;
		Vector2 vector = from;
		vector.Y = from.Y + num4;
		Vector2 vector2 = vector;
		vector = to;
		vector.Y = from.Y + num4 - num2;
		Vector2 vector3 = vector;
		uint num5 = ColorId.FishTimerLureNoCatch.Value();
		for (int i = 0; i < num3; i++)
		{
			Vector2 vector4 = vector2;
			vector = vector2;
			vector.Y = vector2.Y - num4;
			Vector2 vector5 = vector;
			Vector2 vector6 = vector3;
			vector = vector3;
			vector.Y = vector3.Y + num4;
			((ImDrawListPtr)(ref windowDrawList)).AddQuadFilled(vector4, vector5, vector6, vector, num5);
			vector2.Y += thickness;
			vector3.Y += thickness;
		}
		((ImDrawListPtr)(ref windowDrawList)).PopClipRect();
		((ImDrawListPtr)(ref windowDrawList)).AddRect(from, to, num5);
	}

	private void DrawLureBox()
	{
		if (_lureTime >= 0)
		{
			float x = _windowPos.X + _iconSize.X + 2f + (_windowSize.X - _iconSize.X) * (float)_lureTime / (float)(int)GatherBuddy.Config.FishTimerScale;
			float x2 = _windowPos.X + _iconSize.X + 2f + (_windowSize.X - _iconSize.X) * (float)(_lureTime + 5000) / (float)(int)GatherBuddy.Config.FishTimerScale;
			float y = _windowPos.Y + _textLines - 1f;
			DrawHatchedRect(to: new Vector2(x2, _windowPos.Y + _listHeight - 2f * ImGuiHelpers.GlobalScale), from: new Vector2(x, y), thickness: 10f * ImGuiHelpers.GlobalScale);
		}
	}

	static FishTimerWindow()
	{
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0072: Unknown result type (might be due to invalid IL or missing references)
		//IL_0077: Unknown result type (might be due to invalid IL or missing references)
		ITextureProvider textureProvider = Icons.DefaultStorage.TextureProvider;
		GameIconLookup val = new GameIconLookup(1110u, false, true, (ClientLanguage?)null);
		CollectableIcon = textureProvider.GetFromGameIcon(ref val);
		ITextureProvider textureProvider2 = Icons.DefaultStorage.TextureProvider;
		val = new GameIconLookup(1118u, false, true, (ClientLanguage?)null);
		DoubleHookIcon = textureProvider2.GetFromGameIcon(ref val);
		ITextureProvider textureProvider3 = Icons.DefaultStorage.TextureProvider;
		val = new GameIconLookup(1138u, false, true, (ClientLanguage?)null);
		TripleHookIcon = textureProvider3.GetFromGameIcon(ref val);
		QuadHookIcon = Dalamud.Textures.GetFromManifestResource(Assembly.GetExecutingAssembly(), "QuadHookIcon.bmp");
	}
}
