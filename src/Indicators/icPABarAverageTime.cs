// =========================================================================================
// Tool Name:    icPA - Bar Average Time
// Class:        icPABarAverageTime
// Category:     Indicator
// Version:      1.2.0
// Platform:     NinjaTrader 8.0+
// Author:       Istvan Cebrian
// Brand:        icPriceAction
// Website:      https://icpriceaction.com
// Repository:   https://github.com/icPriceAction/bar-average-time
// YouTube:      https://youtube.com/@icPriceAction
// Support:      https://buymeacoffee.com/icpriceaction
//
// License:      Free for personal trading use. Commercial resale, redistribution,
//               or repackaging is strictly prohibited. See LICENSE in official repository.
//
// Description:  Compact chart status readout: average bar time (Tick/Range charts), ATR,
//               current bar range, data feed lag and a time-zone aware clock, on the chart
//               or docked in the chart toolbar.
//
// Changelog:
//   v1.2.0 - Toolbar restyled to the icPA toolbar style: plain theme-coloured readouts that follow light and dark themes.
//   v1.2.0 - Shorter readout labels; periods and details moved into tooltips.
//   v1.2.0 - The toolbar group starts with a grip (three dots): right-click or double-click it to open the indicator properties.
//   v1.2.0 - New Toolbar Position setting (1-5) orders the icPA tools in the chart toolbar; replaces the old "always last" behaviour.
//   v1.2.0 - Lag warnings use amber only: value turns amber at the warning threshold, label too at the alert threshold.
//   v1.2.0 - Removed the Toolbar Style settings and lag colour settings (colours and fonts now come from the theme).
//   v1.1.0 - Added show/hide options for Avg Bar Time and ATR (ATR (1) already had one).
//   v1.1.0 - Added date & clock with selectable time zone and 12h/24h format.
//   v1.1.0 - Added data feed lag readout with warning and alert colours.
//   v1.1.0 - Now works on all bar types; Avg Bar Time hides automatically on non-Tick/Range charts.
//   v1.1.0 - Settings regrouped by feature (saved templates still load).
//   v1.0.0 - Initial public release. Cleaned and optimized by icPriceAction.
// =========================================================================================

#region Using declarations
using System;
using System.Collections;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Serialization;
using NinjaTrader.Data;
using NinjaTrader.Gui;
using NinjaTrader.Gui.Chart;
using NinjaTrader.NinjaScript.DrawingTools;
using Interlocked = System.Threading.Interlocked;
#endregion

// Enums used as indicator properties are declared outside the NinjaTrader namespaces.
// This is NinjaTrader's recommended practice: it avoids naming collisions and
// problems with the auto-generated code / workspace serialization.
// The icPA prefix keeps them unique, so this file can coexist with older private copies.
public enum icPABarAverageTimeDisplayMode
{
	Chart,		// Text drawn on the chart panel
	Toolbar,	// Readouts docked in the chart window's toolbar
	Both
}

// Chart text corners. NT8's TextPosition also has Center, which isn't useful for this
// readout, so the property uses this four-corner enum and maps it to TextPosition.
public enum icPABarAverageTimeTextPosition
{
	TopLeft,
	TopRight,
	BottomLeft,
	BottomRight
}

public enum icPABarAverageTimeClockFormat
{
	TwentyFourHour,	// 14:05:09
	TwelveHour		// 2:05:09 PM
}

// Clock time zones. Exchange and Platform follow NinjaTrader's own settings;
// the cities map to fixed Windows time zones (daylight saving handled automatically).
public enum icPABarAverageTimeClockZone
{
	Exchange,	// The instrument's trading hours time zone
	Platform,	// NinjaTrader's time zone (Tools > Options > General)
	NewYork,
	Chicago,
	London,
	Frankfurt,
	Tokyo,
	Sydney
}

//This namespace holds Indicators in this folder and is required. Do not change it.
namespace NinjaTrader.NinjaScript.Indicators.icPA
{
	/// <summary>
	/// Compact status readout: average bar time (Tick/Range charts only), ATR, ATR (1),
	/// data feed lag and a clock. Output can be drawn on the chart, docked in the chart toolbar, or both.
	/// </summary>
	public class icPABarAverageTime : Indicator
	{
		private const string DrawTag					= "icPABarAverageTimeInfo";
		private const string ToolbarTagPrefix			= "icPA.Toolbar|";	// Tag format shared by all icPA toolbar tools: "icPA.Toolbar|<position>|<class name>"
		private const string StatusCalculating			= "Bar Average Time: Calculating...";
		private const string NoValue					= "--";
		private const int    ClockTimerIntervalMs		= 200;	// Polls often so the clock flips close to the real second change
		private const long   LagStaleTicks				= 30 * TimeSpan.TicksPerSecond;	// No tick for this long -> lag shows "--"

		// icPA toolbar style ------------------------------------------------------
		// Text colours come from the NinjaTrader theme, so the readouts work in light and dark themes.
		// Fonts are never set: they inherit the chart toolbar's theme font and size.
		private const string	ThemeTextKey		= "FontControlBrush";	// Values
		private const string	ThemeMutedKey		= "FontLabelBrush";		// Labels and grip dots
		private const double	LabelValueGap		= 5;	// Space between a label and its value
		private const double	ReadoutSpacing		= 12;	// Space after each readout
		private const double	GripSpaceBefore		= 8;	// Space before the grip
		private const double	GripSpaceAfter		= 4;	// Space between the grip and the first readout
		private static readonly Brush WarningBrush	= FrozenBrush(0xFF, 0xE0, 0x8A, 0x00);	// #E08A00, the only warning colour

		private ATR atr;
		private ATR atr1;

		// Cached state (data thread) ----------------------------------------------
		private bool	isTickOrRangeChart;			// Avg Bar Time only applies to Tick/Range based charts
		private string	atrFormat = "F2";			// Number format for ATR, based on the instrument's tick size
		private double	avgBarSeconds;				// Cached average; only changes when a bar closes
		private bool	avgNeedsUpdate = true;

		// Cached display strings: only re-formatted when the underlying value changes,
		// so ticks that don't change anything allocate nothing.
		private string	avgTimeText;
		private string	atrText;
		private string	atr1Text;
		private double	lastAtrValue	= double.NaN;
		private double	lastAtr1Value	= double.NaN;

		// Last values drawn as chart text (prevents redrawing identical text every tick)
		private bool	chartTextDrawn;
		private string	lastChartAvg, lastChartAtr, lastChartAtr1, lastChartStatus, lastChartClock, lastChartLag;

		// Clock & lag ---------------------------------------------------------------
		private TimeZoneInfo	clockZone;					// Resolved from ClockTimeZone in DataLoaded
		private string			clockFormatString;			// Built once from ShowDate / ShowTime / ClockFormat
		private volatile string	clockText;					// Written on the UI thread, read for chart text
		private volatile string	lagText;					// Written on the UI thread, read for chart text
		private long			ntZoneOffsetTicks;			// UTC offset of NinjaTrader's time zone (Interlocked)
		private long			lagWindowMaxTicks = long.MinValue;	// Worst lag since the last display update (Interlocked)
		private long			lastLagSampleUtcTicks;		// When the last tick was measured (Interlocked)
		private long			displayedLagTicks;			// UI thread only
		private bool			hasLagSample;				// UI thread only
		private int				lagLevel;					// UI thread only: 0 normal, 1 warning, 2 alert
		private int				appliedLagLevel = -1;		// UI thread only: level the lag readout is currently coloured for
		private long			lastClockSecond = -1;		// UI thread only
		private DispatcherTimer	clockTimer;					// UI thread only
		private Action<object>	redrawChartTextAction;		// Cached TriggerCustomEvent callback

		// Toolbar UI (only ever touched on the chart's UI thread) -----------------
		private NinjaTrader.Gui.Chart.Chart chartWindow;
		private StackPanel	toolbarPanel;
		private StackPanel	avgReadout, atrReadout, atr1Readout, lagReadout, clockReadout;
		private TextBlock	avgLabel, avgValue, atrValue, atr1Value, lagLabel, lagValue, clockValue;
		private bool		toolbarAdded;

		// Cross-thread hand-off: the data thread publishes an immutable snapshot,
		// the UI thread applies the latest one. At most one dispatcher call is queued at a time.
		private volatile ToolbarSnapshot toolbarSnapshot;
		private int		toolbarUpdateQueued;		// 0 = idle, 1 = a dispatcher update is pending
		private Action	applyToolbarAction;			// Cached delegate, avoids a closure allocation per update

		private sealed class ToolbarSnapshot
		{
			public readonly string Avg, Atr, Atr1, Status;

			public ToolbarSnapshot(string avg, string atr, string atr1, string status)
			{
				Avg = avg; Atr = atr; Atr1 = atr1; Status = status;
			}

			public bool Matches(string avg, string atr, string atr1, string status)
			{
				return Avg == avg && Atr == atr && Atr1 == atr1 && Status == status;
			}
		}

		protected override void OnStateChange()
		{
			if (State == State.SetDefaults)
			{
				Name				= "icPA - Bar Average Time";
				Description			= "Compact status readout docked in the chart toolbar or drawn on the chart: average bar time, ATR, the current bar's range (ATR 1), "
									+ "data feed lag and a time-zone aware clock. Works on any chart; Avg Bar Time only appears on Tick or Range based charts "
									+ "(including Heiken Ashi / Volumetric / Price on Volume built on Tick or Range).\r\n\n"
									+ "Developed by Istvan Cebrian | https://icpriceaction.com\r"
									+ "Support this free tool: https://buymeacoffee.com/icpriceaction";
				Calculate			= Calculate.OnEachTick;
				DisplayInDataBox	= false;
				DrawOnPricePanel	= false;
				IsChartOnly			= true;
				IsOverlay			= true;
				IsSuspendedWhileInactive = false;

				// 1. General
				DisplayMode			= icPABarAverageTimeDisplayMode.Toolbar;
				ToolbarPosition		= 3;	// icPA defaults: Drawing Toolbar 1, PATS Journal 2, Bar Average Time 3

				// 2. Avg Bar Time
				ShowAvgBarTime		= true;
				AvgBarTimePeriod	= 14;
				ExcludeSessionGaps	= true;

				// 3. ATR
				ShowAtr				= true;
				AtrPeriod			= 14;
				ShowAtr1			= true;

				// 4. Data Feed Lag
				ShowLag				= true;
				LagWarningMs		= 300;
				LagAlertMs			= 1000;

				// 5. Clock
				ShowDate			= false;
				ShowTime			= true;
				ClockTimeZone		= icPABarAverageTimeClockZone.Platform;
				ClockFormat			= icPABarAverageTimeClockFormat.TwentyFourHour;

				// 6. Chart Text
				ChartTextPosition	= icPABarAverageTimeTextPosition.BottomRight;
				VerticalMargin		= 0;
			}
			else if (State == State.DataLoaded)
			{
				atr  = ATR(AtrPeriod);
				atr1 = ATR(1);

				isTickOrRangeChart		= IsTickOrRangeBased(BarsPeriod);
				atrFormat				= "F" + DecimalsFor(TickSize);
				applyToolbarAction		= ApplyToolbarSnapshot;
				redrawChartTextAction	= RedrawChartText;

				clockZone			= ResolveTimeZone(ClockTimeZone);
				clockFormatString	= BuildClockFormat(ShowDate, ShowTime, ClockFormat);
				UpdateNtZoneOffset(DateTime.UtcNow);
			}
			else if (State == State.Historical)
			{
				// ChartControl is available from here; build the toolbar and clock timer on the UI thread.
				if (ChartControl != null)
					ChartControl.Dispatcher.InvokeAsync(SetupUi);
			}
			else if (State == State.Terminated)
			{
				// Always clean up, otherwise the readouts stay in the toolbar and the timer keeps running.
				// Teardown null-checks everything, so it is safe on instances that never built any UI.
				if (ChartControl != null)
					ChartControl.Dispatcher.InvokeAsync(TeardownUi);
			}
		}

		protected override void OnBarUpdate()
		{
			// A new bar means the previous one closed, so the average must be recalculated.
			if (IsFirstTickOfBar)
				avgNeedsUpdate = true;

			// Nothing is plotted, so there's no point formatting/drawing text on every
			// historical bar. Only render on the last historical bar and in real time.
			if (State == State.Historical && CurrentBar < Count - 2)
				return;

			// Avg Bar Time is meaningless on time-based charts, so it hides itself there.
			bool avgActive = ShowAvgBarTime && isTickOrRangeChart;

			int lookback = 1;
			if (avgActive)
				lookback = Math.Max(lookback, AvgBarTimePeriod);
			if (ShowAtr)
				lookback = Math.Max(lookback, AtrPeriod);

			if (CurrentBar < lookback + 1)
			{
				Render(null, null, null, StatusCalculating);
				return;
			}

			string avgShown = null;
			if (avgActive)
			{
				if (avgNeedsUpdate || avgTimeText == null)
				{
					avgBarSeconds	= CalculateAverageBarSeconds();
					avgTimeText		= FormatTime(avgBarSeconds);
					avgNeedsUpdate	= false;
				}
				avgShown = avgTimeText;
			}

			// Re-format only when the value actually changed (NaN start value forces the first format).
			string atrShown = null;
			if (ShowAtr)
			{
				double atrNow = atr[0];
				if (atrNow != lastAtrValue || atrText == null)
				{
					lastAtrValue	= atrNow;
					atrText			= atrNow.ToString(atrFormat, CultureInfo.InvariantCulture);
				}
				atrShown = atrText;
			}

			string atr1Shown = null;
			if (ShowAtr1)
			{
				double atr1Now = atr1[0];
				if (atr1Now != lastAtr1Value || atr1Text == null)
				{
					lastAtr1Value	= atr1Now;
					atr1Text		= atr1Now.ToString(atrFormat, CultureInfo.InvariantCulture);
				}
				atr1Shown = atr1Text;
			}

			Render(avgShown, atrShown, atr1Shown, null);
		}

		protected override void OnMarketData(MarketDataEventArgs marketDataUpdate)
		{
			// Lag = PC clock minus the trade's timestamp. Only live trades are meaningful.
			if (!ShowLag || State != State.Realtime || marketDataUpdate.MarketDataType != MarketDataType.Last)
				return;

			long nowUtc		= DateTime.UtcNow.Ticks;
			long tickUtc	= marketDataUpdate.Time.Ticks - Interlocked.Read(ref ntZoneOffsetTicks);
			long lag		= nowUtc - tickUtc;

			// Keep the worst lag seen since the display last updated (lock-free; the UI thread resets it).
			long current;
			do
			{
				current = Interlocked.Read(ref lagWindowMaxTicks);
				if (lag <= current)
					break;
			}
			while (Interlocked.CompareExchange(ref lagWindowMaxTicks, lag, current) != current);

			Interlocked.Exchange(ref lastLagSampleUtcTicks, nowUtc);
		}

		#region Calculation helpers

		/// <summary>
		/// Average duration of the last N completed bars. The current (still forming) bar is excluded.
		/// A bar's duration = its close time minus the previous bar's close time.
		/// </summary>
		private double CalculateAverageBarSeconds()
		{
			double totalSeconds = 0;
			int count = 0;

			for (int i = 1; i <= AvgBarTimePeriod && CurrentBar - (i + 1) >= 0; i++)
			{
				// The first bar of a session would include the overnight/weekend break,
				// which badly skews the average, so it can optionally be skipped.
				if (ExcludeSessionGaps && Bars.IsFirstBarOfSessionByIndex(CurrentBar - i))
					continue;

				totalSeconds += (Time[i] - Time[i + 1]).TotalSeconds;
				count++;
			}

			return count > 0 ? totalSeconds / count : 0;
		}

		/// <summary>Tick, Range, or a chart type (HA, Volumetric, etc.) built on Tick/Range data.</summary>
		private static bool IsTickOrRangeBased(BarsPeriod period)
		{
			if (period.BarsPeriodType == BarsPeriodType.Tick || period.BarsPeriodType == BarsPeriodType.Range)
				return true;

			bool isDerivedType = period.BarsPeriodType == BarsPeriodType.HeikenAshi
				|| period.BarsPeriodType == BarsPeriodType.PriceOnVolume
				|| period.BarsPeriodType == BarsPeriodType.Volumetric;

			return isDerivedType
				&& (period.BaseBarsPeriodType == BarsPeriodType.Tick || period.BaseBarsPeriodType == BarsPeriodType.Range);
		}

		/// <summary>Number of decimals needed to show the tick size (minimum 2), e.g. 0.25 -> 2, 0.00005 -> 5.</summary>
		private static int DecimalsFor(double tickSize)
		{
			int decimals = 0;
			while (decimals < 10)
			{
				double scaled = tickSize * Math.Pow(10, decimals);
				if (Math.Abs(scaled - Math.Round(scaled)) < 1e-9)
					break;
				decimals++;
			}
			return Math.Max(2, decimals);
		}

		/// <summary>Formats seconds as whole numbers: "12s" or "2m 05s".</summary>
		private static string FormatTime(double totalSeconds)
		{
			// Round to whole seconds first so 59.6s shows as "1m 00s", not "60s".
			int rounded = (int)Math.Round(totalSeconds, MidpointRounding.AwayFromZero);

			if (rounded >= 60)
				return string.Format(CultureInfo.InvariantCulture, "{0}m {1:00}s", rounded / 60, rounded % 60);

			return string.Format(CultureInfo.InvariantCulture, "{0}s", rounded);
		}

		/// <summary>Date/time format string for the clock, or null when neither date nor time is shown.</summary>
		private static string BuildClockFormat(bool showDate, bool showTime, icPABarAverageTimeClockFormat format)
		{
			string timePart = format == icPABarAverageTimeClockFormat.TwelveHour ? "h:mm:ss tt" : "HH:mm:ss";

			if (showDate && showTime)
				return "yyyy-MM-dd " + timePart;
			if (showDate)
				return "yyyy-MM-dd";
			if (showTime)
				return timePart;
			return null;
		}

		/// <summary>Maps the Time Zone choice to a TimeZoneInfo. Anything unavailable falls back to the platform zone.</summary>
		private TimeZoneInfo ResolveTimeZone(icPABarAverageTimeClockZone zone)
		{
			switch (zone)
			{
				case icPABarAverageTimeClockZone.Exchange:
				{
					TimeZoneInfo exchangeZone = Bars != null && Bars.TradingHours != null ? Bars.TradingHours.TimeZoneInfo : null;
					return exchangeZone ?? GetPlatformZone();
				}
				case icPABarAverageTimeClockZone.NewYork:	return FindZone("Eastern Standard Time");
				case icPABarAverageTimeClockZone.Chicago:	return FindZone("Central Standard Time");
				case icPABarAverageTimeClockZone.London:	return FindZone("GMT Standard Time");			// Same clock as Lisbon
				case icPABarAverageTimeClockZone.Frankfurt:	return FindZone("W. Europe Standard Time");
				case icPABarAverageTimeClockZone.Tokyo:		return FindZone("Tokyo Standard Time");
				case icPABarAverageTimeClockZone.Sydney:	return FindZone("AUS Eastern Standard Time");
				default:									return GetPlatformZone();
			}
		}

		private TimeZoneInfo FindZone(string windowsId)
		{
			try
			{
				return TimeZoneInfo.FindSystemTimeZoneById(windowsId);
			}
			catch (Exception)
			{
				// Standard Windows zones; this should only happen on a damaged or unusual Windows install.
				Print(string.Format(CultureInfo.InvariantCulture,
					"{0}: time zone '{1}' was not found on this PC. The clock uses NinjaTrader's time zone instead.", Name, windowsId));
				return GetPlatformZone();
			}
		}

		/// <summary>NinjaTrader's configured time zone (Tools > Options > General), or the PC's zone if unavailable.</summary>
		private static TimeZoneInfo GetPlatformZone()
		{
			TimeZoneInfo ntZone = NinjaTrader.Core.Globals.GeneralOptions != null
				? NinjaTrader.Core.Globals.GeneralOptions.TimeZoneInfo
				: null;

			return ntZone ?? TimeZoneInfo.Local;
		}

		/// <summary>
		/// Tick timestamps arrive in NinjaTrader's configured time zone, which can differ from Windows' zone.
		/// Caching its UTC offset keeps the per-tick lag maths cheap; it is refreshed every second
		/// so daylight-saving changes are picked up.
		/// </summary>
		private static long GetNtZoneOffsetTicks(DateTime utcNow)
		{
			return GetPlatformZone().GetUtcOffset(utcNow).Ticks;
		}

		private void UpdateNtZoneOffset(DateTime utcNow)
		{
			Interlocked.Exchange(ref ntZoneOffsetTicks, GetNtZoneOffsetTicks(utcNow));
		}

		/// <summary>Creates a frozen (thread-safe) solid brush from ARGB components.</summary>
		private static SolidColorBrush FrozenBrush(byte a, byte r, byte g, byte b)
		{
			SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
			brush.Freeze();
			return brush;
		}

		#endregion

		#region Rendering

		/// <summary>
		/// Sends the values to the chart text and/or toolbar depending on DisplayMode.
		/// A null value means "hidden". If status is not null it is shown instead of the values (warm-up).
		/// </summary>
		private void Render(string avgStr, string atrStr, string atr1Str, string status)
		{
			if (DisplayMode != icPABarAverageTimeDisplayMode.Toolbar)
				DrawChartText(avgStr, atrStr, atr1Str, status);

			if (DisplayMode != icPABarAverageTimeDisplayMode.Chart)
				UpdateToolbar(avgStr, atrStr, atr1Str, status);
		}

		private void DrawChartText(string avgStr, string atrStr, string atr1Str, string status)
		{
			if (ChartControl == null)
				return;

			string clock	= clockText;
			string lag		= lagText;

			// Skip the string building and redraw when nothing visible changed (cached strings
			// are reused, so these comparisons are cheap). The clock changes once per second at most.
			if (chartTextDrawn && avgStr == lastChartAvg && atrStr == lastChartAtr && atr1Str == lastChartAtr1
				&& status == lastChartStatus && clock == lastChartClock && lag == lastChartLag)
				return;

			lastChartAvg	= avgStr;
			lastChartAtr	= atrStr;
			lastChartAtr1	= atr1Str;
			lastChartStatus	= status;
			lastChartClock	= clock;
			lastChartLag	= lag;
			chartTextDrawn	= true;

			// Single line, values separated by " | "
			string message = null;
			if (status != null)
				message = status;
			else
			{
				if (avgStr != null)
					message = AppendPart(message, string.Format(CultureInfo.InvariantCulture, "Avg Bar Time ({0}): {1}", AvgBarTimePeriod, avgStr));
				if (atrStr != null)
					message = AppendPart(message, string.Format(CultureInfo.InvariantCulture, "ATR ({0}): {1}", AtrPeriod, atrStr));
				if (atr1Str != null)
					message = AppendPart(message, "ATR (1): " + atr1Str);
			}

			if (lag != null)
				message = AppendPart(message, "Lag: " + lag);
			if (clock != null)
				message = AppendPart(message, clock);

			if (message == null)
			{
				// Everything is switched off: make sure no old text is left on the chart.
				RemoveDrawObject(DrawTag);
				return;
			}

			// Vertical margin: pad with blank lines on the side facing the chart edge.
			if (VerticalMargin > 0)
			{
				string marginStr = new string('\n', VerticalMargin);
				if (ChartTextPosition == icPABarAverageTimeTextPosition.BottomLeft
					|| ChartTextPosition == icPABarAverageTimeTextPosition.BottomRight)
					message += marginStr;
				else
					message = marginStr + message;
			}

			Draw.TextFixed(this, DrawTag, message, ToNativePosition(ChartTextPosition), ChartControl.Properties.ChartText,
				ChartControl.Properties.LabelFont, Brushes.Transparent, Brushes.Transparent, 0);
		}

		/// <summary>Called through TriggerCustomEvent once per second so the chart-text clock and lag keep moving.</summary>
		private void RedrawChartText(object state)
		{
			if (chartTextDrawn)
				DrawChartText(lastChartAvg, lastChartAtr, lastChartAtr1, lastChartStatus);
		}

		private static string AppendPart(string message, string part)
		{
			return message == null ? part : message + "  |  " + part;
		}

		private static TextPosition ToNativePosition(icPABarAverageTimeTextPosition position)
		{
			switch (position)
			{
				case icPABarAverageTimeTextPosition.TopLeft:	return TextPosition.TopLeft;
				case icPABarAverageTimeTextPosition.TopRight:	return TextPosition.TopRight;
				case icPABarAverageTimeTextPosition.BottomLeft:	return TextPosition.BottomLeft;
				default:										return TextPosition.BottomRight;
			}
		}

		/// <summary>
		/// Publishes the latest values for the toolbar and queues a single UI update.
		/// OnEachTick can fire many times a second; unchanged values and already-pending
		/// updates cost nothing on the UI thread.
		/// </summary>
		private void UpdateToolbar(string avgStr, string atrStr, string atr1Str, string status)
		{
			ToolbarSnapshot current = toolbarSnapshot;
			if (current != null && current.Matches(avgStr, atrStr, atr1Str, status))
				return;

			toolbarSnapshot = new ToolbarSnapshot(avgStr, atrStr, atr1Str, status);

			if (ChartControl == null || applyToolbarAction == null)
				return;

			if (Interlocked.Exchange(ref toolbarUpdateQueued, 1) == 0)
				ChartControl.Dispatcher.InvokeAsync(applyToolbarAction);
		}

		/// <summary>UI thread: writes the latest snapshot into the readouts (clock and lag are handled by the timer).</summary>
		private void ApplyToolbarSnapshot()
		{
			// Reset the flag before reading, so a snapshot published after this read queues a new update.
			Interlocked.Exchange(ref toolbarUpdateQueued, 0);

			if (!toolbarAdded)
				return;

			ToolbarSnapshot s = toolbarSnapshot;
			if (s == null)
				return;

			if (s.Status != null)
			{
				// Show the status message in place of the first readout and hide the ATR readouts.
				avgReadout.Visibility	= Visibility.Visible;
				avgLabel.Visibility		= Visibility.Collapsed;
				avgValue.Text			= s.Status;
				atrReadout.Visibility	= Visibility.Collapsed;
				atr1Readout.Visibility	= Visibility.Collapsed;
				return;
			}

			avgReadout.Visibility = s.Avg != null ? Visibility.Visible : Visibility.Collapsed;
			if (s.Avg != null)
			{
				avgLabel.Visibility	= Visibility.Visible;
				avgValue.Text		= s.Avg;
			}

			atrReadout.Visibility = s.Atr != null ? Visibility.Visible : Visibility.Collapsed;
			if (s.Atr != null)
				atrValue.Text = s.Atr;

			atr1Readout.Visibility = s.Atr1 != null ? Visibility.Visible : Visibility.Collapsed;
			if (s.Atr1 != null)
				atr1Value.Text = s.Atr1;
		}

		#endregion

		#region Clock & lag timer (UI thread only)

		private void SetupUi()
		{
			if (DisplayMode != icPABarAverageTimeDisplayMode.Chart)
				AddToolbar();

			if (ShowLag || clockFormatString != null)
				StartClockTimer();
		}

		private void TeardownUi()
		{
			StopClockTimer();
			RemoveToolbar();
		}

		private void StartClockTimer()
		{
			if (clockTimer != null || ChartControl == null)
				return;

			clockTimer = new DispatcherTimer(DispatcherPriority.Background, ChartControl.Dispatcher)
			{
				Interval = TimeSpan.FromMilliseconds(ClockTimerIntervalMs)
			};
			clockTimer.Tick += OnClockTimerTick;
			clockTimer.Start();

			OnClockTimerTick(null, EventArgs.Empty);	// Show the clock straight away
		}

		private void StopClockTimer()
		{
			if (clockTimer == null)
				return;

			clockTimer.Stop();
			clockTimer.Tick -= OnClockTimerTick;
			clockTimer = null;
		}

		private void OnClockTimerTick(object sender, EventArgs e)
		{
			// The timer polls several times a second; only do work when the second changes.
			DateTime utcNow = DateTime.UtcNow;
			long second = utcNow.Ticks / TimeSpan.TicksPerSecond;
			if (second == lastClockSecond)
				return;
			lastClockSecond = second;

			UpdateNtZoneOffset(utcNow);

			clockText = clockFormatString != null && clockZone != null
				? TimeZoneInfo.ConvertTimeFromUtc(utcNow, clockZone).ToString(clockFormatString, CultureInfo.InvariantCulture)
				: null;

			lagText = ShowLag ? BuildLagText(utcNow) : null;

			ApplyClockAndLag();

			// Chart text is drawn from the data side; ask NinjaTrader to run the redraw safely.
			if (DisplayMode != icPABarAverageTimeDisplayMode.Toolbar && State == State.Realtime && redrawChartTextAction != null)
				TriggerCustomEvent(redrawChartTextAction, null);
		}

		/// <summary>Formats the worst lag measured in the last second, e.g. "0.048s". Shows "--" before the first live tick or after 30s without trades.</summary>
		private string BuildLagText(DateTime utcNow)
		{
			long windowMax = Interlocked.Exchange(ref lagWindowMaxTicks, long.MinValue);
			if (windowMax != long.MinValue)
			{
				displayedLagTicks	= windowMax;
				hasLagSample		= true;
			}

			long lastSample = Interlocked.Read(ref lastLagSampleUtcTicks);
			if (!hasLagSample || lastSample == 0 || utcNow.Ticks - lastSample > LagStaleTicks)
			{
				lagLevel = 0;
				return NoValue;
			}

			double ms		= displayedLagTicks / (double)TimeSpan.TicksPerMillisecond;
			double absMs	= Math.Abs(ms);	// A large negative value means the PC clock is out of sync, which is worth flagging too

			lagLevel = absMs >= LagAlertMs ? 2 : absMs >= LagWarningMs ? 1 : 0;

			return (ms / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + "s";
		}

		private void ApplyClockAndLag()
		{
			if (!toolbarAdded)
				return;

			string clock = clockText;
			if (clock != null)
				clockValue.Text = clock;

			string lag = lagText;
			if (lag != null)
			{
				lagValue.Text = lag;

				// Amber is the only warning colour: the value turns amber at the warning
				// threshold, and the label joins it at the alert threshold.
				if (lagLevel != appliedLagLevel)
				{
					appliedLagLevel = lagLevel;

					if (lagLevel >= 1)
						lagValue.Foreground = WarningBrush;
					else
						SetThemeBrush(lagValue, TextBlock.ForegroundProperty, ThemeTextKey, SystemColors.ControlTextBrush);

					if (lagLevel == 2)
						lagLabel.Foreground = WarningBrush;
					else
						SetThemeBrush(lagLabel, TextBlock.ForegroundProperty, ThemeMutedKey, SystemColors.GrayTextBrush);
				}
			}
		}

		#endregion

		#region Toolbar (UI thread only)

		private void AddToolbar()
		{
			if (toolbarAdded || ChartControl == null)
				return;

			chartWindow = Window.GetWindow(ChartControl.Parent) as NinjaTrader.Gui.Chart.Chart;
			if (chartWindow == null)
				return;

			toolbarPanel = new StackPanel
			{
				Orientation			= Orientation.Horizontal,
				VerticalAlignment	= VerticalAlignment.Center,
				Tag					= BuildToolbarTag()
			};

			// The group starts with a grip, the only separator between icPA tools.
			toolbarPanel.Children.Add(CreateGrip());

			TextBlock atrLabel, atr1Label, clockLabel;
			avgReadout   = CreateReadout("Avg bar", AvgBarTooltip(), out avgLabel, out avgValue);
			atrReadout   = CreateReadout("ATR " + AtrPeriod.ToString(CultureInfo.InvariantCulture),
				string.Format(CultureInfo.InvariantCulture, "Average True Range over {0} bars", AtrPeriod), out atrLabel, out atrValue);
			atr1Readout  = CreateReadout("ATR 1", "Current bar's true range (1-period ATR)", out atr1Label, out atr1Value);
			lagReadout   = CreateReadout("Lag", LagTooltip(), out lagLabel, out lagValue);
			clockReadout = CreateReadout(null, ClockTooltip(), out clockLabel, out clockValue);	// The clock shows only its value

			avgReadout.Visibility	= ShowAvgBarTime && isTickOrRangeChart ? Visibility.Visible : Visibility.Collapsed;
			atrReadout.Visibility	= ShowAtr ? Visibility.Visible : Visibility.Collapsed;
			atr1Readout.Visibility	= ShowAtr1 ? Visibility.Visible : Visibility.Collapsed;
			lagReadout.Visibility	= ShowLag ? Visibility.Visible : Visibility.Collapsed;
			clockReadout.Visibility	= clockFormatString != null ? Visibility.Visible : Visibility.Collapsed;

			toolbarPanel.Children.Add(avgReadout);
			toolbarPanel.Children.Add(atrReadout);
			toolbarPanel.Children.Add(atr1Readout);
			toolbarPanel.Children.Add(lagReadout);
			toolbarPanel.Children.Add(clockReadout);

			// MainMenu is the chart window's toolbar strip. The group is inserted among the other
			// icPA tools by Toolbar Position; it is never moved afterwards, and other items are never moved.
			InsertIntoToolbar();

			// A chart window can hold several tabs; only show our readouts when our tab is active.
			chartWindow.MainTabControl.SelectionChanged += OnTabSelectionChanged;
			toolbarPanel.Visibility = IsOurTabSelected() ? Visibility.Visible : Visibility.Collapsed;

			toolbarAdded	= true;
			appliedLagLevel	= -1;	// Force the lag colours to be applied to the new controls

			// Values may already have been published before the toolbar existed (e.g. the last
			// historical bar on a closed market). Show them now instead of waiting for the next tick.
			ApplyToolbarSnapshot();
			ApplyClockAndLag();
		}

		private void RemoveToolbar()
		{
			if (chartWindow != null)
			{
				if (chartWindow.MainTabControl != null)
					chartWindow.MainTabControl.SelectionChanged -= OnTabSelectionChanged;

				if (toolbarPanel != null && chartWindow.MainMenu != null)
					chartWindow.MainMenu.Remove(toolbarPanel);
			}

			toolbarPanel = null;
			chartWindow  = null;
			toolbarAdded = false;
		}

		private string BuildToolbarTag()
		{
			return ToolbarTagPrefix + ToolbarPosition.ToString(CultureInfo.InvariantCulture) + "|" + GetType().Name;
		}

		/// <summary>Reads an icPA toolbar tag ("icPA.Toolbar|position|class name"). Returns false for anything else.</summary>
		private static bool TryParseToolbarTag(object item, out int position, out string className)
		{
			position	= 0;
			className	= null;

			FrameworkElement element = item as FrameworkElement;
			string tag = element != null ? element.Tag as string : null;
			if (tag == null || !tag.StartsWith(ToolbarTagPrefix, StringComparison.Ordinal))
				return false;

			string[] parts = tag.Split('|');
			if (parts.Length < 3 || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out position))
				return false;

			className = parts[2];
			return true;
		}

		/// <summary>
		/// Inserts the group among the icPA toolbar groups: before the first one with a higher position
		/// (or the same position and a class name that sorts after ours), otherwise right after the last
		/// icPA group, or at the end if there are none. Items that aren't icPA groups are never moved.
		/// </summary>
		private void InsertIntoToolbar()
		{
			IList items = chartWindow.MainMenu as IList;
			if (items == null)
			{
				chartWindow.MainMenu.Add(toolbarPanel);
				return;
			}

			string	ownClass		= GetType().Name;
			int		insertAt		= -1;
			int		lastIcpaIndex	= -1;

			for (int i = 0; i < items.Count; i++)
			{
				int		position;
				string	className;
				if (!TryParseToolbarTag(items[i], out position, out className))
					continue;

				lastIcpaIndex = i;

				if (position > ToolbarPosition
					|| (position == ToolbarPosition && string.CompareOrdinal(className, ownClass) > 0))
				{
					insertAt = i;
					break;
				}
			}

			if (insertAt >= 0)
				items.Insert(insertAt, toolbarPanel);
			else if (lastIcpaIndex >= 0)
				items.Insert(lastIcpaIndex + 1, toolbarPanel);
			else
				items.Add(toolbarPanel);
		}

		/// <summary>
		/// Builds one plain readout: a muted label, a 5 px gap, then the value in the theme text colour,
		/// semi-bold with tabular figures. No box, border, background, font family or font size.
		/// A null label gives a value-only readout (the clock).
		/// </summary>
		private StackPanel CreateReadout(string labelText, string tooltip, out TextBlock label, out TextBlock value)
		{
			label = new TextBlock
			{
				Text				= labelText ?? string.Empty,
				Margin				= new Thickness(0, 0, LabelValueGap, 0),
				VerticalAlignment	= VerticalAlignment.Center,
				Visibility			= string.IsNullOrEmpty(labelText) ? Visibility.Collapsed : Visibility.Visible
			};
			SetThemeBrush(label, TextBlock.ForegroundProperty, ThemeMutedKey, SystemColors.GrayTextBrush);

			value = new TextBlock
			{
				Text				= NoValue,
				FontWeight			= FontWeights.SemiBold,
				VerticalAlignment	= VerticalAlignment.Center
			};
			SetThemeBrush(value, TextBlock.ForegroundProperty, ThemeTextKey, SystemColors.ControlTextBrush);

			// Fixed-width digits so numbers don't shift sideways as they change.
			System.Windows.Documents.Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);

			StackPanel readout = new StackPanel
			{
				Orientation			= Orientation.Horizontal,
				VerticalAlignment	= VerticalAlignment.Center,
				Margin				= new Thickness(0, 0, ReadoutSpacing, 0),
				Background			= Brushes.Transparent,	// Lets the tooltip show over the gap between label and value
				ToolTip				= tooltip
			};
			readout.Children.Add(label);
			readout.Children.Add(value);
			return readout;
		}

		/// <summary>
		/// Grip at the start of the group: the same three vertical dots as icPA Drawing Toolbar, in the muted
		/// theme colour. Right-click opens a menu with "Indicator properties..."; double-click opens it directly.
		/// 8 px before the grip, 4 px after it; readouts then use a 12 px gap after each one.
		/// </summary>
		private Border CreateGrip()
		{
			StackPanel dots = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Center };
			for (int i = 0; i < 3; i++)
			{
				// 3 x 3 px dots, 2 px apart (1 px above and below each).
				System.Windows.Shapes.Ellipse dot = new System.Windows.Shapes.Ellipse { Width = 3, Height = 3, Margin = new Thickness(0, 1, 0, 1) };
				SetThemeBrush(dot, System.Windows.Shapes.Shape.FillProperty, ThemeMutedKey, SystemColors.GrayTextBrush);
				dots.Children.Add(dot);
			}

			Border grip = new Border
			{
				Background			= Brushes.Transparent,	// Makes the whole grip area clickable
				Padding				= new Thickness(4, 2, 4, 2),
				Margin				= new Thickness(GripSpaceBefore, 0, GripSpaceAfter, 0),
				VerticalAlignment	= VerticalAlignment.Center,
				Cursor				= System.Windows.Input.Cursors.Hand,
				ToolTip				= Name + " (right-click for options)",
				Child				= dots
			};

			MenuItem properties = new MenuItem { Header = "Indicator properties..." };
			properties.Click += (s, e) => OpenIndicatorProperties();

			ContextMenu menu = new ContextMenu();
			menu.Items.Add(properties);

			grip.MouseRightButtonDown	+= (s, e) => e.Handled = true;
			grip.MouseRightButtonUp		+= (s, e) =>
			{
				menu.PlacementTarget	= grip;
				menu.IsOpen				= true;
				e.Handled				= true;
			};

			grip.MouseLeftButtonDown += (s, e) =>
			{
				if (e.ClickCount > 1)
				{
					OpenIndicatorProperties();
					e.Handled = true;
				}
			};

			return grip;
		}

		/// <summary>Opens this indicator's properties window, the same way as icPA Drawing Toolbar.</summary>
		private void OpenIndicatorProperties()
		{
			if (ChartControl == null)
				return;

			try
			{
				ChartControl.OnIndicatorsHotKey(this, null);
			}
			catch (Exception ex)
			{
				Print(string.Format(CultureInfo.InvariantCulture, "{0}: open indicator properties failed ({1})", Name, (ex.InnerException ?? ex).Message));
			}
		}

		/// <summary>
		/// Binds a colour to a NinjaTrader theme resource, so it follows theme changes live.
		/// Falls back to a system colour only if the theme doesn't define the resource.
		/// </summary>
		private void SetThemeBrush(FrameworkElement element, DependencyProperty property, string resourceKey, Brush fallback)
		{
			object resource = chartWindow != null ? chartWindow.TryFindResource(resourceKey) : null;
			if (resource == null && Application.Current != null)
				resource = Application.Current.TryFindResource(resourceKey);

			if (resource is Brush)
				element.SetResourceReference(property, resourceKey);
			else
				element.SetValue(property, fallback);
		}

		private string AvgBarTooltip()
		{
			return string.Format(CultureInfo.InvariantCulture, "Average time of the last {0} completed bars{1}",
				AvgBarTimePeriod, ExcludeSessionGaps ? ", excluding each session's first bar" : string.Empty);
		}

		private string LagTooltip()
		{
			return string.Format(CultureInfo.InvariantCulture,
				"Data feed lag: PC clock minus the latest trades' timestamps (worst of the last second).\n"
				+ "Amber value from {0} ms, amber label and value from {1} ms. Needs an accurately synced PC clock.",
				LagWarningMs, LagAlertMs);
		}

		private string ClockTooltip()
		{
			string zoneName = clockZone != null ? clockZone.DisplayName : ClockTimeZone.ToString();
			return string.Format(CultureInfo.InvariantCulture, "Clock: {0} ({1})", ClockTimeZone, zoneName);
		}

		private bool IsOurTabSelected()
		{
			if (chartWindow == null || chartWindow.MainTabControl == null)
				return false;

			TabItem selected = chartWindow.MainTabControl.SelectedItem as TabItem;
			ChartTab chartTab = selected != null ? selected.Content as ChartTab : null;
			return chartTab != null && chartTab.ChartControl == ChartControl;
		}

		private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
		{
			// SelectionChanged also bubbles up from combo boxes etc. inside the window,
			// so only react when the added item is actually a chart tab.
			if (toolbarPanel == null || e.AddedItems.Count == 0)
				return;

			TabItem tab = e.AddedItems[0] as TabItem;
			ChartTab chartTab = tab != null ? tab.Content as ChartTab : null;
			if (chartTab == null)
				return;

			toolbarPanel.Visibility = chartTab.ChartControl == ChartControl ? Visibility.Visible : Visibility.Collapsed;
		}

		#endregion

		#region Properties

		// Each feature has its own group. AvgBarTimePeriod must stay declared before AtrPeriod
		// (generated code parameter order). Toolbar colours and fonts come from the NinjaTrader
		// theme (icPA toolbar style), so there are no styling properties.

		// --- 1. General ---

		[Display(Name = "Display Mode", Description = "Show the readout docked in the chart toolbar, drawn on the chart, or both.", Order = 1, GroupName = "1. General")]
		public icPABarAverageTimeDisplayMode DisplayMode { get; set; }

		[Range(1, 5)]
		[TypeConverter(typeof(icPABarAverageTimePositionConverter))]
		[Display(Name = "Toolbar Position", Description = "Where this tool sits in the chart toolbar among the icPA tools: 1 is first (leftmost), 5 is last. Tools with the same number keep a fixed order.", Order = 2, GroupName = "1. General")]
		public int ToolbarPosition { get; set; }

		// --- 2. Avg Bar Time ---

		[Display(Name = "Show Avg Bar Time", Description = "Show the average bar time. Only appears on Tick or Range based charts; hidden automatically on other bar types.", Order = 1, GroupName = "2. Avg Bar Time")]
		public bool ShowAvgBarTime { get; set; }

		[NinjaScriptProperty]
		[Range(1, 1000)]
		[Display(Name = "Period", Description = "Number of completed bars used to calculate the average bar time.", Order = 2, GroupName = "2. Avg Bar Time")]
		public int AvgBarTimePeriod { get; set; }

		[Display(Name = "Exclude Session Gaps", Description = "Skip the first bar of each session in the average so overnight/weekend breaks don't inflate it.", Order = 3, GroupName = "2. Avg Bar Time")]
		public bool ExcludeSessionGaps { get; set; }

		// --- 3. ATR ---

		[Display(Name = "Show ATR", Description = "Show the ATR for the ATR Period.", Order = 1, GroupName = "3. ATR")]
		public bool ShowAtr { get; set; }

		[NinjaScriptProperty]
		[Range(1, 1000)]
		[Display(Name = "ATR Period", Description = "Period for the main ATR calculation.", Order = 2, GroupName = "3. ATR")]
		public int AtrPeriod { get; set; }

		[Display(Name = "Show ATR (1)", Description = "Also show the 1-period ATR (the current bar's true range).", Order = 3, GroupName = "3. ATR")]
		public bool ShowAtr1 { get; set; }

		// --- 4. Data Feed Lag ---

		[Display(Name = "Show Lag", Description = "Show the data feed lag: how far the latest trade's timestamp is behind the PC clock, in seconds. Needs a live connection and an accurately synced PC clock.", Order = 1, GroupName = "4. Data Feed Lag")]
		public bool ShowLag { get; set; }

		[Range(1, 60000)]
		[Display(Name = "Warning Threshold (ms)", Description = "Lag (in milliseconds, either direction) at which the toolbar lag value turns amber.", Order = 2, GroupName = "4. Data Feed Lag")]
		public int LagWarningMs { get; set; }

		[Range(1, 60000)]
		[Display(Name = "Alert Threshold (ms)", Description = "Lag (in milliseconds, either direction) at which the toolbar lag label also turns amber.", Order = 3, GroupName = "4. Data Feed Lag")]
		public int LagAlertMs { get; set; }

		// --- 5. Clock ---

		[Display(Name = "Show Date", Description = "Show the current date (yyyy-MM-dd) in the selected time zone.", Order = 1, GroupName = "5. Clock")]
		public bool ShowDate { get; set; }

		[Display(Name = "Show Time", Description = "Show the current time in the selected time zone.", Order = 2, GroupName = "5. Clock")]
		public bool ShowTime { get; set; }

		[Display(Name = "Time Zone", Description = "Time zone for the date and clock. Exchange = the instrument's trading hours time zone; Platform = NinjaTrader's time zone (Tools > Options > General). Daylight saving is handled automatically.", Order = 3, GroupName = "5. Clock")]
		public icPABarAverageTimeClockZone ClockTimeZone { get; set; }

		[Display(Name = "Time Format", Description = "24-hour (14:05:09) or 12-hour (2:05:09 PM) clock.", Order = 4, GroupName = "5. Clock")]
		public icPABarAverageTimeClockFormat ClockFormat { get; set; }

		// --- 6. Chart Text ---

		[Display(Name = "Position", Description = "Chart corner where the text is placed (Chart or Both display mode).", Order = 1, GroupName = "6. Chart Text")]
		public icPABarAverageTimeTextPosition ChartTextPosition { get; set; }

		[Range(0, 100)]
		[Display(Name = "Vertical Margin (Lines)", Description = "Blank lines between the chart text and the top or bottom chart edge.", Order = 2, GroupName = "6. Chart Text")]
		public int VerticalMargin { get; set; }

		#endregion
	}

	/// <summary>Toolbar Position dropdown: the values 1 to 5 only. Named for this indicator, since all NinjaScript files share one assembly.</summary>
	public class icPABarAverageTimePositionConverter : Int32Converter
	{
		private static readonly int[] Positions = { 1, 2, 3, 4, 5 };

		public override bool GetStandardValuesSupported(ITypeDescriptorContext context) { return true; }

		public override bool GetStandardValuesExclusive(ITypeDescriptorContext context) { return true; }

		public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext context)
		{
			return new StandardValuesCollection(Positions);
		}
	}
}

#region NinjaScript generated code. Neither change nor remove.

namespace NinjaTrader.NinjaScript.Indicators
{
	public partial class Indicator : NinjaTrader.Gui.NinjaScript.IndicatorRenderBase
	{
		private icPA.icPABarAverageTime[] cacheicPABarAverageTime;
		public icPA.icPABarAverageTime icPABarAverageTime(int avgBarTimePeriod, int atrPeriod)
		{
			return icPABarAverageTime(Input, avgBarTimePeriod, atrPeriod);
		}

		public icPA.icPABarAverageTime icPABarAverageTime(ISeries<double> input, int avgBarTimePeriod, int atrPeriod)
		{
			if (cacheicPABarAverageTime != null)
				for (int idx = 0; idx < cacheicPABarAverageTime.Length; idx++)
					if (cacheicPABarAverageTime[idx] != null && cacheicPABarAverageTime[idx].AvgBarTimePeriod == avgBarTimePeriod && cacheicPABarAverageTime[idx].AtrPeriod == atrPeriod && cacheicPABarAverageTime[idx].EqualsInput(input))
						return cacheicPABarAverageTime[idx];
			return CacheIndicator<icPA.icPABarAverageTime>(new icPA.icPABarAverageTime(){ AvgBarTimePeriod = avgBarTimePeriod, AtrPeriod = atrPeriod }, input, ref cacheicPABarAverageTime);
		}
	}
}

namespace NinjaTrader.NinjaScript.MarketAnalyzerColumns
{
	public partial class MarketAnalyzerColumn : MarketAnalyzerColumnBase
	{
		public Indicators.icPA.icPABarAverageTime icPABarAverageTime(int avgBarTimePeriod, int atrPeriod)
		{
			return indicator.icPABarAverageTime(Input, avgBarTimePeriod, atrPeriod);
		}

		public Indicators.icPA.icPABarAverageTime icPABarAverageTime(ISeries<double> input , int avgBarTimePeriod, int atrPeriod)
		{
			return indicator.icPABarAverageTime(input, avgBarTimePeriod, atrPeriod);
		}
	}
}

namespace NinjaTrader.NinjaScript.Strategies
{
	public partial class Strategy : NinjaTrader.Gui.NinjaScript.StrategyRenderBase
	{
		public Indicators.icPA.icPABarAverageTime icPABarAverageTime(int avgBarTimePeriod, int atrPeriod)
		{
			return indicator.icPABarAverageTime(Input, avgBarTimePeriod, atrPeriod);
		}

		public Indicators.icPA.icPABarAverageTime icPABarAverageTime(ISeries<double> input , int avgBarTimePeriod, int atrPeriod)
		{
			return indicator.icPABarAverageTime(input, avgBarTimePeriod, atrPeriod);
		}
	}
}

#endregion
