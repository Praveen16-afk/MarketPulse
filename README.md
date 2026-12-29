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

Follow NSE stocks on Android, compare daily price movements and keep a personal watchlist on your phone.

<p align="center">
  <strong><a href="design/screenshots/explore.png">Stock Search</a></strong> · <strong><a href="design/screenshots/watchlist.png">Watchlist Preview</a></strong> · <strong><a href="https://www.nseindia.in/nse-mcp">NSE MCP</a></strong>
</p>

## 🧠 Project Overview

A stock’s latest quote and its last published close can differ. When your connection drops, the last price you saw may also be several hours old. MarketPulse keeps the source time or trading date beside the price and shows when the phone fetched it.

MarketPulse is an **Android-only personal research app**. It connects directly to the National Stock Exchange of India’s MCP servers. You can inspect a market mover, follow its price history and save the symbol without creating an account.

<p align="center">
  <img src="design/screenshots/explore.png" width="250" alt="Explore screen with an NSE symbol search field">
  <img src="design/screenshots/watchlist.png" width="250" alt="Empty watchlist with a link to Explore">
</p>

*Android emulator captures. A new watchlist starts empty.*

## ✨ Features

| Screen | What you can do |
|---|---|
| **Markets** | Compare available indices and switch between the top five gainers and losers. Tap a mover to open its quote. |
| **Explore** | Submit a partial symbol or company name, or open an exact symbol directly. Typing alone sends no requests. |
| **Stock details** | Inspect the delayed price, changes, trading range, previous close, volume and available 52-week extremes. Tap the star to save or remove the stock. |
| **Price history** | Compare closing prices and daily candles across **1W**, **1M**, **3M**, **6M** and **1Y**. The chart opens at **1M**. |
| **Watchlist** | Open saved stocks, check dated closing prices, pull to refresh and confirm removal. |
| **Updates** | Generate a market digest or weekly watchlist recap, open earlier entries by date and delete a digest. |
| **Settings** | Enable local reminders, select individual times, send a test, check the app version and clear the market cache. Debug builds also expose NSE MCP diagnostics and a worker test. |

## 📊 From a Symbol to a Trading Session

Enter `TCS` in **Explore**, choose **Open TCS quote** and tap **View price history**. Slide one finger across the line to read the closing price on the nearest trading date. Switch to **Candles** for open, high, low, close and available volume.

Pinch to zoom, pan with two fingers and tap the selected range to reset the view. A vertical swipe scrolls the page. The [touch layer](Views/PriceChart.Touch.cs) works with the loaded series. Moving the crosshair never queries SQLite or NSE.

## 📰 Market Digests

Open **Updates → Generate Market Digest** for a snapshot. Refresh **Markets** or **Watchlist** first if you want newer inputs. The [digest service](Services/MarketDigestService.cs) reuses available session data and asks NSE for missing sections only when you generate a digest. Opening Updates or reading history makes no market requests.

- **Daily snapshot.** Counts cover featured indices with a reported percentage change. The details show index values, up to five gainers and five losers, and saved stocks with their latest published closes. Best and worst comparisons require at least two comparable watchlist changes with matching dates.
- **Weekly recap.** Save a stock, turn on **Weekly recap** and tap **Generate Market Digest**. For each symbol the app compares the last available unadjusted close in two consecutive completed Monday–Friday periods. The latest period rolls forward on Saturday in India. The return is `(later close − earlier close) / earlier close × 100`. Check both dates in the digest. Missing weeks show **N/A**. Splits, bonus issues or missing sessions can affect comparisons.
- **Coverage.** A weekly request reuses chart history and requests missing history for up to five saved stocks, newest first. Open **1M** history for other symbols before generating again. The daily index and mover feeds cannot establish weekly returns, so weekly recaps cover the watchlist only.
- **Reading a digest.** Each snapshot keeps its generation time, available NSE timestamps or trading dates and original fetch times. Partial results remain readable. If all usable data is missing, try again after reconnecting. Rules use reported values and arithmetic only. They make no market status claims, forecasts or trading recommendations.

### Digest types and intended times

The [schedule definitions](Models/MarketDigest.cs) use **Asia/Kolkata (IST)** regardless of the device timezone. The six daily slots run Monday to Friday with the holiday exclusions below. These times are targets for local reminders. Generating a digest requires an explicit action in Updates.

| Digest | Intended time in IST |
|---|---|
| Market opening | 9:20 AM |
| Morning update | 11:00 AM |
| Midday update | 1:00 PM |
| Pre-closing update | 3:00 PM |
| Closing summary | 3:45 PM |
| End-of-day recap | 8:00 PM |
| Weekly recap | Saturday at 10:00 AM |
| Manual digest | On demand |

**Session history** shows the latest digest first and groups earlier entries by their generation date in India. Open **View full digest** or an earlier entry to inspect the figures or delete it. History is limited to 200 entries or 30 days, whichever comes first, and ends when Android terminates the process. Reminder delivery never adds an entry to this history.

## 🔔 Android Reminders

Reminders are **off by default**. Open **Settings → Market reminders**, allow notifications and select the times you want. Android 13 and newer require the **POST_NOTIFICATIONS** runtime permission. MarketPulse asks only when you enable reminders. If you deny or revoke access, allow notifications in Android settings and enable reminders again.

| Channel | Purpose |
|---|---|
| Daily market updates | Weekday slots from 9:20 AM through 3:45 PM and tests |
| End-of-day summaries | Weekday 8:00 PM reminder |
| Weekly recaps | Saturday 10:00 AM watchlist reminder |

The [notification service](Platforms/Android/MarketNotifications.cs) stores preferences and the last delivered slot locally. [WorkManager](https://developer.android.com/develop/background-work/background-tasks/persistent) persists one-time requests, uniquely named by slot and intended instant. Turning a slot off cancels its pending work. Turning all reminders off also cancels pending tests and removes displayed reminders.

- **Delivery.** The [worker](Platforms/Android/MarketDigestWorker.cs) arranges the next occurrence before posting through Android NotificationManager. It skips superseded slots and deliveries 45 minutes or more late. Transient errors allow two retries with exponential backoff starting at 30 seconds. The next app resume also checks the schedule.
- **Offline.** No worker needs a network connection. Weekday reminders can point to a manual digest generated that day in India. Saturday reminders look for a weekly recap from the same day. Tests can use the latest session digest. Tapping opens the corresponding details while available, or **Updates** after deletion, cache clearing or process death. Market figures stay out of Android notification history.
- **Calendar.** The [schedule](Services/ReminderSchedule.cs) skips regular weekday slots on published NSE cash-market holidays for [2026](https://nsearchives.nseindia.com/content/circulars/CMTR71775.pdf), including the [January amendment](https://nsearchives.nseindia.com/content/circulars/CMTR72260.pdf), and [2027](https://nsearchives.nseindia.com/content/circulars/CMTR78111.pdf). Special sessions, later amendments and future calendars require manual updates. A reminder never confirms that trading is underway.
- **Android limits.** WorkManager can reschedule after reboot. Delivery can be delayed by Doze, battery restrictions, device policies and vendor task managers. Force-stopping the app can prevent delivery until you open it again. There are no exact alarms, always-running services or cloud messages.
- **Permissions.** The existing INTERNET permission supports foreground NSE calls. WorkManager also merges WAKE_LOCK, ACCESS_NETWORK_STATE, RECEIVE_BOOT_COMPLETED and FOREGROUND_SERVICE into the manifest. These reminders use ordinary delayed work and never start a foreground service.

## 🏗️ System Architecture

```mermaid
flowchart TB
    subgraph phone["Android · MarketPulse"]
        ui["MAUI Shell and XAML pages"] --> vm["C# view models"]
        vm --> client["NseMcpService"]
        vm --> cache["In-memory market cache"]
        client --> cache
        vm --> db[("SQLite watchlist")]
        vm --> digest["MarketDigestService · session history"]
        digest --> cache
        digest --> client
        digest --> db
        ui --> prefs["Reminder preferences"]
        prefs --> work["WorkManager · one-time requests"]
        work --> worker["MarketDigestWorker"]
        worker -->|Read session history only| digest
        worker --> notify["NotificationManager"]
        notify -->|Tap| ui
    end
    client -->|Streamable HTTP over HTTPS| cm["NSE cash market"]
    client -->|Streamable HTTP over HTTPS| bhav["NSE Bhavcopy"]
```

[Shell](AppShell.xaml) owns five tabs with separate routes for stock and digest details. [MauiProgram](MauiProgram.cs) registers the shared database, digest service and market cache alongside transient pages, view models and MCP services. [Theme resources](Resources/Styles) follow the Android system theme.

## 🛠️ Tech Stack

| Layer | Technology | Purpose |
|---|---|---|
| Interface | .NET 10 MAUI, C#, native XAML | Shell navigation, bindings and light and dark themes |
| Market data | `ModelContextProtocol.Core` 2.5.0 | Direct requests to the two official MCP endpoints |
| Charts | `LiveChartsCore.SkiaSharpView.Maui` 2.2.0 | Line and OHLC candlestick rendering |
| Persistence | `sqlite-net-pcl` 1.11.285 | Asynchronous watchlist access |
| Local reminders | [Xamarin.AndroidX.Work.Runtime 2.10.3](https://www.nuget.org/packages/Xamarin.AndroidX.Work.Runtime/2.10.3) | WorkManager scheduling with Android API 21 support and the project's AndroidX Lifecycle versions |
| Diagnostics | `Microsoft.Extensions.Logging.Debug` 10.0.0 | Debug logging |

## 🔌 NSE MCP Integration

The [NSE client](Services/NseMcpService.cs) opens a connection for each operation and shares it across related calls. No API key or separate server is configured in this project.

| Server | Tools | Data used |
|---|---|---|
| [Cash market](https://mcp.nseindia.in/cmmkt/mcp) | `cm_get_live_indices`, `cm_get_live_gainers`, `cm_get_live_losers` | Delayed index values and market movers |
| Cash market | `cm_get_stock_quote` | Individual quote and source timestamp |
| [Bhavcopy](https://mcp.nseindia.in/bhavcopy/cm/mcp) | `search_symbols`, `get_bulk_quote` | Symbol matches and dated closing snapshots in batches of up to 50 symbols |
| Bhavcopy | `get_stock_history`, `get_corporate_actions` | Daily OHLCV and corporate action context |

[History requests](Services/NseMcpService.History.cs) use up to three months per call and pass `next_end_date` back as `endDate` for older sessions. The chart orders valid dates, removes duplicates and skips missing sessions. Prices are **unadjusted**. Splits or bonus issues can produce a discontinuity.

## 🗄️ Database and Persistence

[WatchlistDatabase](Data/WatchlistDatabase.cs) creates `watchlist.db3` under `FileSystem.AppDataDirectory`. Its `WatchlistItem` table stores the uppercase symbol as the primary key, the optional company name and `AddedUtc`. The newest entry appears first.

**Offline behavior depends on the app process.** You can revisit cached prices and charts without a connection while Android keeps the process alive. If Android ends the process, saved stocks remain available offline. Prices require another successful request.

| Data in memory | Marked stale after | Retention |
|---|---|---|
| Indices and movers | 5 minutes | One snapshot per section |
| Individual quotes | 5 minutes | Up to 128 symbols |
| Watchlist closes | 5 minutes | Up to 256 symbols |
| Price history | 24 hours | Up to 16 symbols with up to one year each |

The [session cache](Services/MarketCache.cs) uses the payload type and symbol or section name as its key. It evicts the oldest written entries at capacity. Freshness measures time since a successful fetch. **Stale** is a warning, never a market-open signal or a trigger for polling.

- **Refresh** requests an update. A failed request keeps the last usable data and its original timestamps. Times are shown in IST. Closing snapshots and daily history use trading dates.
- **Settings → Clear Cache** removes session responses, digest history and current search results. It preserves your saved stocks. Use **Refresh** or pull down to repopulate the screen.
- **Storage boundary.** Market quotes and chart records stay out of SQLite. See [data usage](#data-usage) for the reason.

## 📁 Project Structure

```text
MarketPulse/
├── Data/                       SQLite watchlist access
├── Models/                     Market feeds, OHLC, saved stocks, digests and IST slots
├── Platforms/Android/          Entry points, manifest, worker, notification service and icon
├── Resources/                  Icons, fonts, images and XAML styles
├── Services/                   NSE MCP client, history, session cache, digests and IST scheduling
├── ViewModels/                 Screen state, commands and cancellation
├── Views/                      XAML pages including Updates, digest details and charts
├── design/screenshots/         Android screenshots used in this README
├── App.xaml                    Shared resource dictionaries
├── AppShell.xaml               Tabs and first-run navigation
├── MarketPulse.csproj          Android target and NuGet dependencies
└── MauiProgram.cs              MAUI startup and dependency registration
```

## ⚙️ Local Development Setup

### 1. Check prerequisites

Use Git, PowerShell 7 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) with the [MAUI Android workload](https://learn.microsoft.com/en-us/dotnet/maui/get-started/installation?view=net-maui-10.0). The [Android build dependencies](https://learn.microsoft.com/en-us/dotnet/android/getting-started/installation/dependencies) include OpenJDK 21, SDK Platform 36, Build Tools 36.0.0 and Platform Tools.

The [project](MarketPulse.csproj) targets `net10.0-android` only and declares API 21 as its minimum. The verified development setup used SDK 10.0.405, MAUI 10.0.110 and an API 36 emulator. The commands below assume `adb` and, for virtual devices, `emulator` are available in your terminal. Use your IDE's SDK tools if those commands are outside your search path.

```powershell
dotnet --version
dotnet workload list
adb version
```

If `maui-android` is missing on a new development machine, install it with `dotnet workload install maui-android`. Use Android SDK Manager to check the platform and build tools. No credentials or signing secrets are needed for the Debug build.

### 2. Restore and build the Android APK

Open PowerShell in the root of your MarketPulse checkout. Keep this terminal open for the installation steps.

```powershell
dotnet restore MarketPulse.csproj
if ($LASTEXITCODE) { throw 'Restore failed' }
dotnet build MarketPulse.csproj -f net10.0-android -c Debug -m:1 -p:EmbedAssembliesIntoApk=true --no-restore --nologo
if ($LASTEXITCODE) { throw 'Build failed' }
$apk = 'bin/Debug/net10.0-android/com.marketpulse.app-Signed.apk'
Get-Item $apk
```

Embedding the assemblies lets the APK run without an IDE deployment session. The APK uses a development signing key. Production signing and store distribution are pending.

### 3. Choose an Android device

**Emulator.** Create an API 36 virtual device in Android Device Manager. Start it there or list the installed virtual devices and start one in a second terminal.

```powershell
emulator -list-avds
$avd = Read-Host 'Virtual device name'
emulator -avd $avd
```

**Physical phone.** Enable developer options and USB debugging, connect with a data cable and approve debugging for the trusted development computer. Check the phone appears as `device` in the list below. If it shows `unauthorized`, unlock it and review the authorization prompt.

### 4. Install and launch

Back in the project terminal, choose the serial shown by [Android Debug Bridge](https://developer.android.com/tools/adb). Explicit selection keeps the install on the intended phone or emulator.

```powershell
adb devices
$serial = Read-Host 'Target device serial'
adb -s $serial install --no-incremental -r $apk
if ($LASTEXITCODE) { throw 'APK installation failed' }
```

Open **MarketPulse** from the launcher. On first use, tap **Explore Markets**. Later launches open Markets directly.

<details>
<summary><strong>Launch from PowerShell on the API 36 emulator</strong></summary>

```powershell
$activity = (adb -s $serial shell cmd package resolve-activity --brief com.marketpulse.app | Select-Object -Last 1).Trim()
if ($activity -notlike 'com.marketpulse.app/*') { throw 'Launcher activity unavailable' }
adb -s $serial shell am start -W -n $activity
```

The `-r` installation option preserves app data when the signing key is compatible. A signature mismatch requires the matching key for an in-place update. Uninstalling can delete the watchlist.

</details>

## 🧭 Engineering Decisions and Trade-offs

| Decision | Trade-off |
|---|---|
| Direct MCP connections | No separate service to operate. Availability, delays and request limits depend on NSE. |
| Separate closing and intraday quotes | The watchlist can load several stocks in one request. Its dated close can differ from the delayed price on the details page. |
| Memory-only market cache | Repeat visits work during a connection loss. A cold start needs connectivity to retrieve market data. |
| Trading sessions on the horizontal axis | Weekends, holidays and missing sessions do not introduce synthetic candles. Equal spacing represents successive sessions. |
| Explicit refresh | Background work only delivers reminders. The user decides when to request another snapshot. |

## 🧪 Testing

Use a Debug build and a test device. Keep the app process running for the first five checks.

| Check | Expected result |
|---|---|
| **First fetch** | Open Markets, a mover and an exact symbol. Look for separate NSE source and app fetch times. |
| **Watchlist** | Save a stock, revisit the watchlist and verify one row with the close date. Cancel a removal and verify it remains. |
| **Chart** | Load **1M**, switch chart types and drag over the plot. The selected date and actual prices change. Try a pinch and two-finger pan. |
| **Connection loss** | After a successful quote and history request, enable airplane mode. Reopen that symbol from Watchlist and its chart. Retry a refresh and check that the prior values and timestamps remain visible. |
| **Freshness and recovery** | Leave a snapshot open for five minutes. Its label changes to **Stale** without another fetch. Restore connectivity and refresh. Check the fetch time advances even if the exchange timestamp is unchanged. |
| **Manual digest** | Generate two snapshots in Updates. Compare the counts, signs, dates and prices with Markets and Watchlist. Open an earlier entry, return and check both Android themes. |
| **Weekly recap** | Load a saved stock’s **1M** chart. Enable **Weekly recap** and check the two dated closes and percentage against that history. |
| **Offline digests** | In airplane mode, open an earlier digest and delete it. Generate from cached sections. A saved symbol with no cached close should appear as unavailable. |
| **Offline restart** | Force-stop the app, disable connectivity and reopen it. Saved symbols remain in Watchlist. Prices, charts and digest history are unavailable. Generation should report missing data. |
| **Clear Cache** | Reconnect, load data and choose **Settings → Clear Cache**. Check that prices disappear and the watchlist survives. Refresh explicitly to request data again. |

For a connection issue, open **Settings → NSE MCP diagnostics** in Debug. Select a server, test connectivity, discover tools and request a single sample. Avoid repeated requests when NSE reports a limit.

### Testing local notifications

1. On Android 13+, enable **Market reminders** and deny the permission. Check that the switch returns to off. Allow access through Android settings, enable reminders and try **Send test notification**.
2. Tap the notification. With no history, expect Updates. Generate a digest and repeat the test to open its details. Delete the entry or clear the cache before tapping again to check the fallback.
3. In Debug, use **Test worker in 20 seconds**. Try it in the foreground, in airplane mode, after pressing Home, after removing the task from Recents and with the screen locked. Allow extra time for Android scheduling.
4. Queue the test twice before it runs and expect one pending test. Queue another and turn reminders off. Verify that it stays cancelled. Re-enable, change individual slots and check preferences after reopening.
5. On a test device, reboot with reminders enabled, unlock and check the next eligible slot. Android force-stop is a separate case and can block pending work.

**API 36 emulator results.** A pending test ran after reboot without opening the app when WorkManager’s reboot receiver was enabled. In a separate test, rebooting immediately after re-enabling reminders left that receiver disabled. The pending test ran only after reopening MarketPulse. If delivery stops after a restart, open the app once and check the notification switch and Android channel settings. Physical device and vendor-specific power behavior remain unverified.

## ⚠️ Known Limitations

- Company-name matching is inconsistent. An exact NSE symbol is the most reliable lookup. Some responses omit company names, market capitalization or other fields.
- Published data can be delayed or incomplete. A recent fetch can return a previous trading day’s close. Price history is daily and subject to NSE availability.
- Device performance varies. Gesture checks on an emulator do not establish a physical device frame rate.
- Digests stay in memory and cannot be shared. Reminder delivery is approximate. Production signing and store publishing are unfinished.

## 🔭 Upcoming Features

Planned work includes market news and company announcements in **Updates** and a release signing workflow. Automated market retrieval would require explicit authorization.

<a id="data-usage"></a>

## 📜 Data Source and Usage

Market data comes from the [National Stock Exchange of India’s MCP servers](https://www.nseindia.in/nse-mcp). MarketPulse is for personal information and learning. It does not provide investment advice or execute trades.

NSE restricts redistribution and commercial use. Its [Terms of Use](https://www.nseindia.in/static/nse-terms-of-use) restrict electronic storage and automated collection. The [MCP disclaimer](https://www.nseindia.in/nse-mcp) provides no verified authorization for unattended scheduled requests. Workers never query NSE or generate fresh digests. The [copyright notice](https://www.nseindia.in/static/nse-copyright) describes limited personal downloads. Permission to persist retrieved MCP prices or derived summaries could not be verified. Digests stay out of SQLite and have no sharing action.

The [MIT license](LICENSE) covers the application code. NSE retains its rights in its data.

Keep this README current when features, dependencies, setup steps or the architecture change.
