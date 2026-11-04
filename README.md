# icPA - Bar Average Time for NinjaTrader 8

[![NinjaTrader 8](https://img.shields.io/badge/Platform-NinjaTrader%208-black.svg)](https://ninjatrader.com)
[![License: Personal Use](https://img.shields.io/badge/License-Personal%20Use-6E6E6E.svg)](#license)
[![Support: Buy Me a Coffee](https://img.shields.io/badge/Support-Buy%20Me%20a%20Coffee-FFDD00?logo=buy-me-a-coffee&logoColor=black)](https://buymeacoffee.com/icpriceaction)
[![YouTube Guide](https://img.shields.io/badge/YouTube-Watch%20Walkthrough-red.svg)](https://youtube.com/@icPriceAction)
[![Website](https://img.shields.io/badge/Website-icpriceaction.com-111213.svg)](https://icpriceaction.com)

A specialized Indicator engineered for Price Action day trading. It shows how long your recent tick or range bars took to complete on average, alongside the ATR and the current bar's true range, right in the chart toolbar or on the chart itself or both (as in the screenshot).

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

## ⚡ Key Features

- **Average Bar Time:** Measures the average duration of the last N completed tick or range bars (e.g. `45s` or `2m 05s`), so you can see at a glance whether the market is speeding up or slowing down. The bar still forming is never included.
- **Session Gap Filter:** Optionally skips the first bar of each session, so overnight and weekend breaks don't inflate the average.
- **ATR & ATR (1) Readout:** Shows the ATR for your chosen period plus the current bar's true range, formatted to the instrument's tick size.
- **Toolbar Docking:** Values can sit in compact boxes in the chart window's toolbar, keeping the price panel completely clear. In multi-tab chart windows, they only show while their own tab is active. They can also be drawn on the chart in any of the four corners, or both.
- **PATS & Context Aligned:** Designed for Price Action principles and disciplined futures execution.
- **Zero Chart Lag:** Native C# execution optimized to prevent UI freezes on high-frequency tick charts.
- **Clean Visuals:** Complementary default palette that preserves candlestick clarity without chart clutter.
- **Fully Customizable:** Configure periods, display mode, colors, font size and offsets via the native NT8 settings panel.

---

## ⚠️ Prerequisites & Data Requirements

- **Bar type:** Tick or Range charts. It also works on Heiken Ashi, Volumetric or Price on Volume charts built on Tick or Range data. On any other bar type it shows a notice and prints a one-time warning to the Output window.
- **Tick Replay:** Not required.
- **Calculate mode:** Defaults to **On Each Tick**, so the ATR values update live. With On Bar Close they only update when a bar closes.
- **Warm-up:** Values appear once the chart has more bars than the larger of the two periods. Until then the readout shows "Calculating...".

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
7. Open any Tick or Range chart, press `Ctrl + I`, find **icPA - Bar Average Time** in the **icPA** folder, and add it.

---

## ⚙️ Parameters & Configuration

| Parameter | Group | Type | Default | Description |
| :--- | :--- | :--- | :--- | :--- |
| Avg Bar Time Period | 1. General | Integer (1–1000) | 14 | Number of completed bars used to calculate the average bar time. |
| ATR Period | 1. General | Integer (1–1000) | 14 | Period for the main ATR calculation. |
| Exclude Session Gaps | 1. General | True / False | True | Skips the first bar of each session in the average, so overnight/weekend breaks don't inflate it. Skipped bars are not replaced by older ones. |
| Display Mode | 2. Visuals | Chart / Toolbar / Both | Toolbar | Show the values on the chart, docked in the chart toolbar, or both. |
| Show ATR (1) | 2. Visuals | True / False | True | Also show the 1-period ATR (the current bar's true range). |
| Chart Text Position | 2. Visuals | Top Left / Top Right / Bottom Left / Bottom Right | Bottom Right | Chart corner where the text is placed (Chart or Both display mode). |
| Toolbar Label Color | 2. Visuals | Color | #000000 | Text color of the labels in the toolbar boxes. |
| Toolbar Value Color | 2. Visuals | Color | #000000 | Text color of the values in the toolbar boxes. |
| Toolbar Box Border Color | 2. Visuals | Color | #AAAAAA | Border color of the toolbar boxes. |
| Toolbar Box Background | 2. Visuals | Color | #E3E3E3 | Background color of the toolbar boxes. |
| Toolbar Font Size | 2. Visuals | Number (8–24) | 12 | Font size of the text in the toolbar boxes. |
| Chart Vertical Margin (Lines) | 3. Offsets & Thresholds | Integer (0–100) | 0 | Blank lines between the chart text and the top or bottom chart edge. |

---

## 📝 Changelog

- **v1.0.0** (2026-10-31) - Initial public release. Cleaned and optimized by icPriceAction.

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