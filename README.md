<p align="center">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white">
  <img alt=".NET MAUI" src="https://img.shields.io/badge/.NET-MAUI-512BD4?style=for-the-badge&logo=dotnet&logoColor=white">
  <img alt="Android" src="https://img.shields.io/badge/Android-00765A?style=for-the-badge&logo=android&logoColor=white">
  <br>
  <img alt="NSE MCP" src="https://img.shields.io/badge/NSE-MCP-173552?style=for-the-badge">
  <img alt="LiveCharts2" src="https://img.shields.io/badge/LiveCharts2-2.2.0-00765A?style=for-the-badge">
  <img alt="SQLite" src="https://img.shields.io/badge/SQLite-003B57?style=for-the-badge&logo=sqlite&logoColor=white">
</p>

# 📈 MarketPulse — Your Personal Market Companion

Follow NSE stocks, compare price history and keep a personal watchlist on Android. No account required.

<p align="center">
  <strong><a href="https://github.com/Praveen16-afk/MarketPulse/releases">Download APK</a></strong> · <strong><a href="#screenshots">Screenshots</a></strong> · <strong><a href="#quick-start">Build from source</a></strong> · <strong><a href="LICENSE">MIT License</a></strong>
</p>

## 🧠 Project Overview

MarketPulse connects directly to [NSE India’s MCP servers](https://www.nseindia.in/nse-mcp). Open a market mover or search for a symbol like `TCS`, then slide across its chart to inspect a trading session. Tap the star to save the stock for later.

<a id="screenshots"></a>

## 📱 App Preview

<p align="center">
  <a href="design/screenshots/explore.png"><img src="design/screenshots/explore.png" width="30%" alt="Explore tab with a search field for a company or NSE symbol"></a>
  &nbsp;
  <a href="design/screenshots/watchlist.png"><img src="design/screenshots/watchlist.png" width="30%" alt="Empty watchlist with a shortcut to explore stocks"></a>
  &nbsp;
  <a href="design/screenshots/settings.png"><img src="design/screenshots/settings.png" width="27%" alt="Settings with dark mode selected and background activity off"></a>
</p>
<p align="center"><em>Explore · Watchlist · Settings</em><br>Android emulator screenshots in dark mode. Tap an image to enlarge it.</p>

## ✨ Features

| Screen | What you can do |
|---|---|
| **Markets** | Compare six NSE indices and see the top five gainers and losers. |
| **Explore** | Search by company name or symbol and open a delayed quote. |
| **Stock details** | Switch between line and candlestick charts from **1W** to **1Y**. Inspect daily prices and volume, pinch to zoom or pan with two fingers. |
| **Watchlist** | Save stocks on your phone and refresh their latest closing prices. |
| **Updates** | Generate a market digest or compare two weeks of watchlist closes. |
| **Settings** | Choose a light, dark or system theme, clear the cache and manage reminders. |

## 📦 Install v1.0.0

Download **`MarketPulse-1.0.0-release.apk`** (44.04 MiB) from [GitHub Releases](https://github.com/Praveen16-afk/MarketPulse/releases) and open it on a 64-bit Android 5.0+ device (ARM64 or x86-64).

**Tested on Android 16** · The signed release passed checks on a physical CPH2705 covering all six indices, TCS quotes, both chart types across 23 trading sessions, watchlist persistence after restart and manual digests.

<details>
<summary>🔐 Verify the APK checksum</summary>

The SHA-256 checksum of the installed APK matched the signed release file.

```text
A10CC8B145CBE70B3FE5BC72B9EE431AF456DC66EBCAA4A0053EE040ED0E804A
```

</details>

<a id="quick-start"></a>

## 🛠️ Tech Stack & Quick Start

Built with **.NET 10 MAUI**, C#, native XAML, LiveCharts2 and SQLite. To build locally, install the .NET 10 SDK, MAUI Android workload, JDK 21 and Android SDK Platform 36.

```sh
dotnet build MarketPulse.slnx -f net10.0-android -c Debug
dotnet run --file Tests/Checks.cs
```

All 21 [offline checks](Tests/Checks.cs) passed for v1.0.0.

## 📜 Data & Privacy

Your watchlist stays on your phone. Prices, charts and digests stay in memory for the current session. Reminders are off by default and never fetch market data in the background.

NSE data may be delayed or incomplete. For personal research only. See [NSE’s terms of use](https://www.nseindia.in/static/nse-terms-of-use).
