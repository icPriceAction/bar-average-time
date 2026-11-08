# icPA - Bar Average Time for NinjaTrader 8

[![NinjaTrader 8](https://img.shields.io/badge/Platform-NinjaTrader%208-black.svg)](https://ninjatrader.com)
[![License: Personal Use](https://img.shields.io/badge/License-Personal%20Use-6E6E6E.svg)](#license)
[![Support: Buy Me a Coffee](https://img.shields.io/badge/Support-Buy%20Me%20a%20Coffee-FFDD00?logo=buy-me-a-coffee&logoColor=black)](https://buymeacoffee.com/icpriceaction)
[![YouTube Guide](https://img.shields.io/badge/YouTube-Watch%20Walkthrough-red.svg)](https://youtube.com/@icPriceAction)
[![Website](https://img.shields.io/badge/Website-icpriceaction.com-111213.svg)](https://icpriceaction.com)

A specialized Indicator engineered for day trading. It puts a compact status strip in your chart toolbar (or on the chart) showing how fast bars are printing, the ATR, the current bar's range, your data feed lag and a time-zone aware clock.

---

## 📺 Video Walkthrough & Setup

Watch the complete breakdown of parameters, price action context, and chart examples on YouTube:

[![Watch the Video](assets/preview.png)](https://youtube.com/@icPriceAction)

> **[▶ Click here to watch the full YouTube walkthrough](https://youtube.com/@icPriceAction)**

---

## ☕ Support the Project

All tools by **icPriceAction** are **100% free and open-source for personal trading use**. There are no paywalls, subscriptions, or locked features and there never will be!

Developing, optimizing for zero latency on multiple charts/instruments, and maintaining documentation and releases takes a **considerable amount of personal time and ongoing effort**. 

If this tool saves you screen time, improves your execution, or cleans up your charts, buying a coffee is the best way to support continued development:

<p align="left">
  <a href="https://buymeacoffee.com/icpriceaction" target="_blank">
    <img src="https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png" alt="Buy Me A Coffee" width="190">
  </a>
</p>

> **[☕ Support Development on Buy Me a Coffee](https://buymeacoffee.com/icpriceaction)**

---

## 🆕 What's New in v1.1.0

- **Show/hide each value:** separate switches for Avg Bar Time, ATR and ATR (1).
- **Date & clock:** optional date and time in Exchange, Platform, New York, Chicago, London, Frankfurt, Tokyo or Sydney time, with daylight saving handled automatically and a 12h/24h option.
- **Data feed lag:** shows how far live trade timestamps are behind your PC clock, with warning and alert colours.
- **Works on all bar types:** ATR, ATR (1), lag and clock now work on minute, second, Renko and other charts. Avg Bar Time hides itself automatically on charts that aren't Tick or Range based.
- **Settings regrouped by feature.** Templates and workspaces saved with v1.0.0 still load.

---

## ⚡ Key Features

- **Average Bar Time:** Measures the average duration of the last N completed tick or range bars (e.g. `45s` or `2m 05s`), so you can see at a glance whether the market is speeding up or slowing down. The bar still forming is never included, and the first bar of each session can be skipped so overnight and weekend breaks don't inflate the average.
- **ATR & ATR (1) Readout:** Shows the ATR for your chosen period plus the current bar's true range, formatted to the instrument's tick size.
- **Data Feed Lag:** Compares each live trade's timestamp with your PC clock and shows the worst lag of the last second (e.g. `0.048s`). The value changes colour when it passes your warning and alert thresholds, so you know when your chart is falling behind the market.
- **Time-Zone Clock:** Optional date and time in the exchange's time zone, NinjaTrader's time zone or one of six major trading centres, in 12h or 24h format. The toolbar clock keeps running even when the market is closed.
- **Toolbar Docking:** Values sit in compact boxes in the chart window's toolbar, keeping the price panel completely clear. In multi-tab chart windows they only show while their own tab is active. They can also be drawn in any corner of the chart, or both.
- **PATS & Context Aligned:** Designed for Price Action principles and disciplined futures execution.
- **Zero Chart Lag:** Native C# execution optimized to prevent UI freezes on high-frequency tick charts.
- **Clean Visuals:** Complementary default palette that preserves candlestick clarity without chart clutter.
- **Fully Customizable:** Configure every value, colour, threshold and position via the native NT8 settings panel.

---

## ⚠️ Prerequisites & Data Requirements

- **Bar type:** Works on any chart. **Avg Bar Time** only appears on Tick or Range charts (including Heiken Ashi, Volumetric or Price on Volume charts built on Tick or Range data) and is hidden automatically elsewhere.
- **Tick Replay:** Not required.
- **Calculate mode:** Defaults to **On Each Tick**, so the ATR values update live. With On Bar Close they only update when a bar closes. Lag is measured from every live trade regardless of this setting.
- **Lag needs a live connection and an accurate PC clock.** The reading is your PC clock minus the trade's timestamp, so a drifting Windows clock shifts the number. Sync your clock regularly, and judge the lag by its jumps from your usual baseline rather than the exact figure. A large negative value usually means your PC clock is out of sync. The lag shows `--` until the first live trade, and after 30 seconds with no trades.
- **Warm-up:** Values appear once the chart has more bars than the periods of the values you show. Until then the readout shows "Calculating...". The lag and clock are not affected.

---

## 📥 Installation Guide

1. Head to the **[Releases](https://github.com/icPriceAction/bar-average-time/releases)** tab of this repository.
2. Download the latest release `.zip` file.
   - *Note: Do NOT extract or unzip the file.*
3. Open **NinjaTrader 8**.
4. In the Control Center, navigate to:
   `Tools` ➔ `Import` ➔ `NinjaScript Add-On...`
5. Select the downloaded `.zip` file and click **Open**.
6. A success dialog will appear confirming the tool has been imported.
7. Open any chart, press `Ctrl + I`, find **icPA - Bar Average Time** in the **icPA** folder, and add it.

---

## ⚙️ Parameters & Configuration

| Parameter | Group | Type | Default | Description |
| :--- | :--- | :--- | :--- | :--- |
| Display Mode | 1. General | Chart / Toolbar / Both | Toolbar | Show the readout docked in the chart toolbar, drawn on the chart, or both. |
| Show Avg Bar Time | 2. Avg Bar Time | True / False | True | Show the average bar time. Only appears on Tick or Range based charts; hidden automatically on other bar types. |
| Period | 2. Avg Bar Time | Integer (1–1000) | 14 | Number of completed bars used to calculate the average bar time. |
| Exclude Session Gaps | 2. Avg Bar Time | True / False | True | Skips the first bar of each session in the average, so overnight/weekend breaks don't inflate it. Skipped bars are not replaced by older ones. |
| Show ATR | 3. ATR | True / False | True | Show the ATR for the ATR Period. |
| ATR Period | 3. ATR | Integer (1–1000) | 14 | Period for the main ATR calculation. |
| Show ATR (1) | 3. ATR | True / False | True | Also show the 1-period ATR (the current bar's true range). |
| Show Lag | 4. Data Feed Lag | True / False | True | Show the data feed lag in seconds: how far the latest trades' timestamps are behind your PC clock. |
| Warning Threshold (ms) | 4. Data Feed Lag | Integer (1–60000) | 300 | Lag, in either direction, at which the toolbar lag value turns the warning colour. |
| Warning Color | 4. Data Feed Lag | Color | #B06A10 | Toolbar lag value colour at the warning threshold. |
| Alert Threshold (ms) | 4. Data Feed Lag | Integer (1–60000) | 1000 | Lag, in either direction, at which the toolbar lag value turns the alert colour. |
| Alert Color | 4. Data Feed Lag | Color | #B02A2A | Toolbar lag value colour at the alert threshold. |
| Show Date | 5. Clock | True / False | False | Show the current date (yyyy-MM-dd) in the selected time zone. |
| Show Time | 5. Clock | True / False | True | Show the current time in the selected time zone. |
| Time Zone | 5. Clock | Exchange / Platform / NewYork / Chicago / London / Frankfurt / Tokyo / Sydney | Platform | Time zone for the date and clock. Exchange is the instrument's trading hours time zone (e.g. Chicago for CME futures); Platform is NinjaTrader's time zone setting. London also matches Lisbon. Daylight saving is handled automatically. |
| Time Format | 5. Clock | 24-hour / 12-hour | 24-hour | `14:05:09` or `2:05:09 PM`. |
| Label Color | 6. Toolbar Style | Color | #000000 | Text colour of the labels in the toolbar boxes. |
| Value Color | 6. Toolbar Style | Color | #000000 | Text colour of the values in the toolbar boxes. |
| Box Border Color | 6. Toolbar Style | Color | #AAAAAA | Border colour of the toolbar boxes. |
| Box Background | 6. Toolbar Style | Color | #E3E3E3 | Background colour of the toolbar boxes. |
| Font Size | 6. Toolbar Style | Number (8–24) | 12 | Font size of the text in the toolbar boxes. |
| Position | 7. Chart Text | Top Left / Top Right / Bottom Left / Bottom Right | Bottom Right | Chart corner where the text is placed (Chart or Both display mode). |
| Vertical Margin (Lines) | 7. Chart Text | Integer (0–100) | 0 | Blank lines between the chart text and the top or bottom chart edge. |

*Lag colours apply to the toolbar only; chart text is drawn in a single colour.*

---

## 📝 Changelog

- **v1.1.0** - Show/hide options for each value, date & clock with time zone and 12h/24h format, data feed lag readout with warning/alert colours, support for all bar types, and settings regrouped by feature.
- **v1.0.0** - Initial public release. Cleaned and optimized by icPriceAction.

---

## 🐛 Bug Reports & Feature Requests

Found an issue or have an enhancement idea?
Please submit an issue on the [Issues tab](https://github.com/icPriceAction/bar-average-time/issues).

---

## License

Free for personal trading use. Commercial resale, redistribution, or repackaging is strictly prohibited. See [LICENSE](LICENSE).

---

## ⚖️ Disclaimer

Futures trading involves substantial risk of loss and is not suitable for every investor. All indicators, drawing tools, strategies, and documentation provided by **icPriceAction** are for educational and analytical purposes only. Nothing herein constitutes financial or investment advice. Automated strategies can lose money and may behave differently in live markets than in simulation or backtests.

NinjaTrader® is a registered trademark of NinjaTrader, LLC. icPriceAction is an independent developer with no official affiliation to NinjaTrader, LLC.