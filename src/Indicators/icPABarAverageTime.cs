// =========================================================================================
// Tool Name:    icPA - Bar Average Time
// Class:        icPABarAverageTime
// Category:     Indicator
// Version:      1.0.0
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
// Description:  Shows how long recent tick- or range-based bars took to complete on average,
//               plus ATR and the current bar's true range, on the chart or docked in the toolbar.
//
// Changelog:
//   v1.0.0 - Initial public release. Cleaned and optimized by icPriceAction.
// =========================================================================================

#region Using declarations
using System;
using System.Collections;
using System.Collections.Specialized;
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
#endregion

// Enums used as indicator properties are declared outside the NinjaTrader namespaces.
// This is NinjaTrader's recommended practice: it avoids naming collisions and
// problems with the auto-generated code / workspace serialization.
// The icPA prefix keeps it unique, so this file can coexist with older private copies.
public enum icPABarAverageTimeDisplayMode
{
	Chart,		// Text drawn on the chart panel
	Toolbar,	// Boxes docked in the chart window's toolbar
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

//This namespace holds Indicators in this folder and is required. Do not change it.
namespace NinjaTrader.NinjaScript.Indicators.icPA
{
	/// <summary>
	/// Shows the average time tick/range-based bars take to complete, plus ATR values.
	/// Output can be drawn on the chart, docked in the chart toolbar, or both.
	/// </summary>
	public class icPABarAverageTime : Indicator
	{
		private const string DrawTag					= "icPABarAverageTimeInfo";
		private const string ToolbarTag					= "icPABarAverageTime.Toolbar";	// Marks our toolbar panels (all instances)
		private const string StatusInvalidChart			= "Bar Average Time: Tick/Range charts only";
		private const string StatusCalculating			= "Bar Average Time: Calculating...";
		private const int    MaxRelocationsPerWindow	= 10;	// Safety cap against toolbar "move to end" ping-pong
		private const double RelocationWindowSeconds	= 2.0;

		private ATR atr;
		private ATR atr1;

		// Cached state (data thread) ----------------------------------------------
		private bool	isValidPeriod;				// Evaluated once in DataLoaded instead of on every tick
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
		private string	lastChartAvg, lastChartAtr, lastChartAtr1, lastChartStatus;

		// Toolbar UI (only ever touched on the chart's UI thread) -----------------
		private NinjaTrader.Gui.Chart.Chart chartWindow;
		private StackPanel	toolbarPanel;
		private Border		avgBox, atrBox, atr1Box;
		private TextBlock	avgLabel, avgValue, atrValue, atr1Value;
		private bool		toolbarAdded;
		private DateTime	relocationWindowStart = DateTime.MinValue;
		private int			relocationCount;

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
				Description			= "Shows the average time recent tick- or range-based bars took to complete, plus ATR and the current bar's true range (ATR 1), "
									+ "drawn on the chart or docked in the chart toolbar. Requires a Tick or Range chart (or Heiken Ashi / Volumetric / Price on Volume built on Tick or Range).\r\n"
									+ "Developed by Istvan Cebrian | https://icpriceaction.com\r"
					                + "Support this free tool: https://buymeacoffee.com/icpriceaction";
				Calculate			= Calculate.OnEachTick;
				DisplayInDataBox	= false;
				DrawOnPricePanel	= false;
				IsChartOnly			= true;
				IsOverlay			= true;
				IsSuspendedWhileInactive = false;

				// 1. General
				AvgBarTimePeriod	= 14;
				AtrPeriod			= 14;
				ExcludeSessionGaps	= true;

				// 2. Visuals
				DisplayMode			= icPABarAverageTimeDisplayMode.Toolbar;
				ShowAtr1			= true;
				ChartTextPosition	= icPABarAverageTimeTextPosition.BottomRight;

				// Toolbar styling: black text on light grey boxes (complements the #E6E7E8 chart background)
				ToolbarLabelBrush		= FrozenBrush(0xFF, 0x00, 0x00, 0x00);	// #FF000000
				ToolbarValueBrush		= FrozenBrush(0xFF, 0x00, 0x00, 0x00);	// #FF000000
				ToolbarBorderBrush		= FrozenBrush(0xFF, 0xAA, 0xAA, 0xAA);	// #FFAAAAAA
				ToolbarBackgroundBrush	= FrozenBrush(0xFF, 0xE3, 0xE3, 0xE3);	// #FFE3E3E3
				ToolbarFontSize			= 12;

				// 3. Offsets & Thresholds
				VerticalMargin		= 0;
			}
			else if (State == State.Configure)
			{
				// Brushes restored from templates/workspaces or picked in the property grid may not
				// be frozen; an unfrozen brush cannot be used on the chart's UI thread.
				ToolbarLabelBrush		= FreezeCopy(ToolbarLabelBrush);
				ToolbarValueBrush		= FreezeCopy(ToolbarValueBrush);
				ToolbarBorderBrush		= FreezeCopy(ToolbarBorderBrush);
				ToolbarBackgroundBrush	= FreezeCopy(ToolbarBackgroundBrush);
			}
			else if (State == State.DataLoaded)
			{
				atr  = ATR(AtrPeriod);
				atr1 = ATR(1);

				isValidPeriod		= IsTickOrRangeBased(BarsPeriod);
				atrFormat			= "F" + DecimalsFor(TickSize);
				applyToolbarAction	= ApplyToolbarSnapshot;

				// One-time prerequisite warning (DataLoaded runs once per live instance).
				if (!isValidPeriod)
					Print(string.Format(CultureInfo.InvariantCulture,
						"{0} ({1}): this indicator only works on Tick or Range based charts. Current bar type: {2}.",
						Name, Instrument != null ? Instrument.FullName : "?", BarsPeriod.BarsPeriodType));
			}
			else if (State == State.Historical)
			{
				// ChartControl is available from here; build the toolbar on the UI thread.
				if (ChartControl != null && DisplayMode != icPABarAverageTimeDisplayMode.Chart)
					ChartControl.Dispatcher.InvokeAsync(AddToolbar);
			}
			else if (State == State.Terminated)
			{
				// Always clean up, otherwise the boxes stay in the toolbar after the indicator is removed.
				// RemoveToolbar null-checks everything, so it is safe on instances that never built a toolbar.
				if (ChartControl != null)
					ChartControl.Dispatcher.InvokeAsync(RemoveToolbar);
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

			if (!isValidPeriod)
			{
				Render(null, null, null, StatusInvalidChart);
				return;
			}

			int minBarsRequired = Math.Max(AvgBarTimePeriod, AtrPeriod) + 1;
			if (CurrentBar < minBarsRequired)
			{
				Render(null, null, null, StatusCalculating);
				return;
			}

			if (avgNeedsUpdate || avgTimeText == null)
			{
				avgBarSeconds	= CalculateAverageBarSeconds();
				avgTimeText		= FormatTime(avgBarSeconds);
				avgNeedsUpdate	= false;
			}

			// Re-format only when the value actually changed (NaN start value forces the first format).
			double atrNow = atr[0];
			if (atrNow != lastAtrValue || atrText == null)
			{
				lastAtrValue	= atrNow;
				atrText			= atrNow.ToString(atrFormat, CultureInfo.InvariantCulture);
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

			Render(avgTimeText, atrText, atr1Shown, null);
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

		/// <summary>Creates a frozen (thread-safe) solid brush from ARGB components.</summary>
		private static SolidColorBrush FrozenBrush(byte a, byte r, byte g, byte b)
		{
			SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
			brush.Freeze();
			return brush;
		}

		/// <summary>Returns a frozen version of the brush (the brush itself if it is already frozen).</summary>
		private static Brush FreezeCopy(Brush brush)
		{
			if (brush == null || brush.IsFrozen)
				return brush;

			Brush copy = brush.Clone();
			if (copy.CanFreeze)
				copy.Freeze();
			return copy;
		}

		#endregion

		#region Rendering

		/// <summary>
		/// Sends the values to the chart text and/or toolbar depending on DisplayMode.
		/// If status is not null it is shown instead of the values (errors / warm-up).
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

			// Skip the string building and redraw when nothing visible changed (cached strings
			// are reused, so these comparisons are cheap).
			if (chartTextDrawn && avgStr == lastChartAvg && atrStr == lastChartAtr
				&& atr1Str == lastChartAtr1 && status == lastChartStatus)
				return;

			lastChartAvg	= avgStr;
			lastChartAtr	= atrStr;
			lastChartAtr1	= atr1Str;
			lastChartStatus	= status;
			chartTextDrawn	= true;

			// Single line, values separated by " | "
			string message = status ?? string.Format(CultureInfo.InvariantCulture,
				"Avg Bar Time ({0}): {1}  |  ATR ({2}): {3}", AvgBarTimePeriod, avgStr, AtrPeriod, atrStr);

			if (status == null && atr1Str != null)
				message += "  |  ATR (1): " + atr1Str;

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

			if (System.Threading.Interlocked.Exchange(ref toolbarUpdateQueued, 1) == 0)
				ChartControl.Dispatcher.InvokeAsync(applyToolbarAction);
		}

		/// <summary>UI thread: writes the latest snapshot into the toolbar boxes.</summary>
		private void ApplyToolbarSnapshot()
		{
			// Reset the flag before reading, so a snapshot published after this read queues a new update.
			System.Threading.Interlocked.Exchange(ref toolbarUpdateQueued, 0);

			if (!toolbarAdded)
				return;

			ToolbarSnapshot s = toolbarSnapshot;
			if (s == null)
				return;

			if (s.Status != null)
			{
				// Show the status message in the first box and hide the ATR boxes.
				avgLabel.Text		= string.Empty;
				avgValue.Text		= s.Status;
				atrBox.Visibility	= Visibility.Collapsed;
				atr1Box.Visibility	= Visibility.Collapsed;
				return;
			}

			avgLabel.Text		= string.Format(CultureInfo.InvariantCulture, "Avg Bar ({0})", AvgBarTimePeriod);
			avgValue.Text		= s.Avg;
			atrValue.Text		= s.Atr;
			atrBox.Visibility	= Visibility.Visible;

			atr1Box.Visibility = s.Atr1 != null ? Visibility.Visible : Visibility.Collapsed;
			if (s.Atr1 != null)
				atr1Value.Text = s.Atr1;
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
				Margin				= new Thickness(8, 0, 4, 0),	// Gap from any other docked indicator
				Tag					= ToolbarTag
			};

			TextBlock atrLabel, atr1Label;
			avgBox  = CreateBox(string.Format(CultureInfo.InvariantCulture, "Avg Bar ({0})", AvgBarTimePeriod), out avgLabel, out avgValue);
			atrBox  = CreateBox(string.Format(CultureInfo.InvariantCulture, "ATR ({0})", AtrPeriod), out atrLabel, out atrValue);
			atr1Box = CreateBox("ATR (1)", out atr1Label, out atr1Value);
			atr1Box.Visibility = ShowAtr1 ? Visibility.Visible : Visibility.Collapsed;

			toolbarPanel.Children.Add(avgBox);
			toolbarPanel.Children.Add(atrBox);
			toolbarPanel.Children.Add(atr1Box);

			// MainMenu is the chart window's toolbar strip. Adding appends to the end.
			chartWindow.MainMenu.Add(toolbarPanel);

			// Other toolbars (e.g. a docked drawing toolbar or another indicator) may be
			// added after us, depending on load order. Watch the collection and move
			// ourselves back to the end whenever something else is added.
			INotifyCollectionChanged menuNotifier = chartWindow.MainMenu as INotifyCollectionChanged;
			if (menuNotifier != null)
				menuNotifier.CollectionChanged += OnMainMenuChanged;

			// Also re-check once the window has finished loading, in case something
			// was inserted without raising a notification we caught.
			chartWindow.Dispatcher.BeginInvoke(new Action(EnsureLastInToolbar), DispatcherPriority.ApplicationIdle);

			// A chart window can hold several tabs; only show our boxes when our tab is active.
			chartWindow.MainTabControl.SelectionChanged += OnTabSelectionChanged;
			toolbarPanel.Visibility = IsOurTabSelected() ? Visibility.Visible : Visibility.Collapsed;

			toolbarAdded = true;

			// Values may already have been published before the toolbar existed (e.g. the last
			// historical bar on a closed market). Show them now instead of waiting for the next tick.
			ApplyToolbarSnapshot();
		}

		private void RemoveToolbar()
		{
			if (chartWindow != null)
			{
				if (chartWindow.MainTabControl != null)
					chartWindow.MainTabControl.SelectionChanged -= OnTabSelectionChanged;

				INotifyCollectionChanged menuNotifier = chartWindow.MainMenu as INotifyCollectionChanged;
				if (menuNotifier != null)
					menuNotifier.CollectionChanged -= OnMainMenuChanged;

				if (toolbarPanel != null && chartWindow.MainMenu != null)
					chartWindow.MainMenu.Remove(toolbarPanel);
			}

			toolbarPanel = null;
			chartWindow  = null;
			toolbarAdded = false;
		}

		private void OnMainMenuChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			// Only care about additions. The collection can't be modified while it is
			// raising this event, so the move is deferred to the next dispatcher cycle.
			if (e.Action != NotifyCollectionChangedAction.Add || chartWindow == null || e.NewItems == null)
				return;

			// Ignore our own panels (this instance or another icPA Bar Average Time instance in the
			// same window). Reacting to them is what would make two instances swap places forever.
			bool foreignAdded = false;
			foreach (object item in e.NewItems)
			{
				if (!IsOwnToolbarItem(item))
				{
					foreignAdded = true;
					break;
				}
			}

			if (foreignAdded)
				chartWindow.Dispatcher.BeginInvoke(new Action(EnsureLastInToolbar), DispatcherPriority.Background);
		}

		/// <summary>Moves our panel to the end of the toolbar if any other tool's item is after it.</summary>
		private void EnsureLastInToolbar()
		{
			if (chartWindow == null || toolbarPanel == null)
				return;

			IList items = chartWindow.MainMenu as IList;
			if (items == null || items.Count == 0)
				return;

			int index = items.IndexOf(toolbarPanel);
			if (index < 0)
				return;	// Not present (being removed): nothing to do

			bool foreignAfter = false;
			for (int i = index + 1; i < items.Count; i++)
			{
				if (!IsOwnToolbarItem(items[i]))
				{
					foreignAfter = true;
					break;
				}
			}

			if (!foreignAfter)
				return;

			// Safety cap: another add-on using the same "stay last" trick could otherwise
			// keep swapping places with us. After too many moves in a short window, give up.
			DateTime now = DateTime.UtcNow;
			if ((now - relocationWindowStart).TotalSeconds > RelocationWindowSeconds)
			{
				relocationWindowStart	= now;
				relocationCount			= 0;
			}
			if (++relocationCount > MaxRelocationsPerWindow)
				return;

			// Remove + Add raises CollectionChanged with our own (tagged) panel, which is ignored.
			chartWindow.MainMenu.Remove(toolbarPanel);
			chartWindow.MainMenu.Add(toolbarPanel);
		}

		private static bool IsOwnToolbarItem(object item)
		{
			FrameworkElement element = item as FrameworkElement;
			return element != null && ToolbarTag.Equals(element.Tag);
		}

		/// <summary>Builds one bordered "Label  Value" box.</summary>
		private Border CreateBox(string labelText, out TextBlock label, out TextBlock value)
		{
			label = new TextBlock
			{
				Text				= labelText,
				Foreground			= ToolbarLabelBrush,
				FontSize			= ToolbarFontSize,
				Margin				= new Thickness(0, 0, 6, 0),
				VerticalAlignment	= VerticalAlignment.Center
			};

			// Monospaced, right-aligned value with a minimum width so the boxes don't
			// jump around as digits change on every tick.
			value = new TextBlock
			{
				Text				= "--",
				Foreground			= ToolbarValueBrush,
				FontSize			= ToolbarFontSize,
				FontFamily			= new FontFamily("Consolas"),
				FontWeight			= FontWeights.SemiBold,
				MinWidth			= ToolbarFontSize * 3.5,
				TextAlignment		= TextAlignment.Right,
				VerticalAlignment	= VerticalAlignment.Center
			};

			StackPanel content = new StackPanel { Orientation = Orientation.Horizontal };
			content.Children.Add(label);
			content.Children.Add(value);

			return new Border
			{
				BorderBrush			= ToolbarBorderBrush,
				Background			= ToolbarBackgroundBrush,
				BorderThickness		= new Thickness(1),
				CornerRadius		= new CornerRadius(3),
				Padding				= new Thickness(6, 1, 6, 1),
				Margin				= new Thickness(2, 0, 2, 0),
				VerticalAlignment	= VerticalAlignment.Center,
				Child				= content
			};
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

		// --- 1. General ---
		// The two periods are NinjaScriptProperty (part of the indicator's signature);
		// Exclude Session Gaps is not, but lives in the same group for convenience.

		[NinjaScriptProperty]
		[Range(1, 1000)]
		[Display(Name = "Avg Bar Time Period", Description = "Number of completed bars used to calculate the average bar time.", Order = 1, GroupName = "1. General")]
		public int AvgBarTimePeriod { get; set; }

		[NinjaScriptProperty]
		[Range(1, 1000)]
		[Display(Name = "ATR Period", Description = "Period for the main ATR calculation.", Order = 2, GroupName = "1. General")]
		public int AtrPeriod { get; set; }

		[Display(Name = "Exclude Session Gaps", Description = "Skip the first bar of each session in the average so overnight/weekend breaks don't inflate it.", Order = 3, GroupName = "1. General")]
		public bool ExcludeSessionGaps { get; set; }

		// --- 2. Visuals (visual only, so not NinjaScriptProperty) ---

		[Display(Name = "Display Mode", Description = "Show on the chart, docked in the chart toolbar, or both.", Order = 1, GroupName = "2. Visuals")]
		public icPABarAverageTimeDisplayMode DisplayMode { get; set; }

		[Display(Name = "Show ATR (1)", Description = "Also show the 1-period ATR (the current bar's true range).", Order = 2, GroupName = "2. Visuals")]
		public bool ShowAtr1 { get; set; }

		[Display(Name = "Chart Text Position", Description = "Chart corner where the text is placed (Chart or Both display mode).", Order = 3, GroupName = "2. Visuals")]
		public icPABarAverageTimeTextPosition ChartTextPosition { get; set; }

		// Brushes can't be XML-serialized directly, so each has a hidden string twin
		// that NinjaTrader uses when saving templates/workspaces.

		[XmlIgnore]
		[Display(Name = "Toolbar Label Color", Description = "Text color of the labels in the toolbar boxes.", Order = 4, GroupName = "2. Visuals")]
		public Brush ToolbarLabelBrush { get; set; }

		[Browsable(false)]
		public string ToolbarLabelBrushSerializable
		{
			get { return Serialize.BrushToString(ToolbarLabelBrush); }
			set { ToolbarLabelBrush = Serialize.StringToBrush(value); }
		}

		[XmlIgnore]
		[Display(Name = "Toolbar Value Color", Description = "Text color of the values in the toolbar boxes.", Order = 5, GroupName = "2. Visuals")]
		public Brush ToolbarValueBrush { get; set; }

		[Browsable(false)]
		public string ToolbarValueBrushSerializable
		{
			get { return Serialize.BrushToString(ToolbarValueBrush); }
			set { ToolbarValueBrush = Serialize.StringToBrush(value); }
		}

		[XmlIgnore]
		[Display(Name = "Toolbar Box Border Color", Description = "Border color of the toolbar boxes.", Order = 6, GroupName = "2. Visuals")]
		public Brush ToolbarBorderBrush { get; set; }

		[Browsable(false)]
		public string ToolbarBorderBrushSerializable
		{
			get { return Serialize.BrushToString(ToolbarBorderBrush); }
			set { ToolbarBorderBrush = Serialize.StringToBrush(value); }
		}

		[XmlIgnore]
		[Display(Name = "Toolbar Box Background", Description = "Background color of the toolbar boxes.", Order = 7, GroupName = "2. Visuals")]
		public Brush ToolbarBackgroundBrush { get; set; }

		[Browsable(false)]
		public string ToolbarBackgroundBrushSerializable
		{
			get { return Serialize.BrushToString(ToolbarBackgroundBrush); }
			set { ToolbarBackgroundBrush = Serialize.StringToBrush(value); }
		}

		[Range(8, 24)]
		[Display(Name = "Toolbar Font Size", Description = "Font size of the text in the toolbar boxes.", Order = 8, GroupName = "2. Visuals")]
		public double ToolbarFontSize { get; set; }

		// --- 3. Offsets & Thresholds ---

		[Range(0, 100)]
		[Display(Name = "Chart Vertical Margin (Lines)", Description = "Blank lines between the chart text and the top or bottom chart edge.", Order = 1, GroupName = "3. Offsets & Thresholds")]
		public int VerticalMargin { get; set; }

		#endregion
	}
}