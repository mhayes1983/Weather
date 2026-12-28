# Weather

Shows live readings and an almanac from your Ambient Weather stations on the home page, a 16-day forecast, weather maps, and two comparison pages: daily lows and highs from several forecast sources in one 16-day table, and snow, rain and wind for one storm across several towns. Days well above or below normal are highlighted.

It opens on Topsham, ME (04086) and works with any US ZIP code. It shows current forecasts only, so there is no database.

## Features

- Station page with current conditions, trends, wet bulb, estimated cloud base and degree days, and 24-hour charts with a 7-day view, refreshed every minute, with cards and charts you can reorder and collapse (the Almanac and Outdoor air cards collapse but stay in place)
- Almanac for yesterday, today and tomorrow: high, low, precipitation and snow against the normal and the record, sunrise, sunset, hours of daylight and how they've changed, moon times and phase, and the tides near the coast, river levels at the nearest NWS gauges, and an aurora line when it might be seen
- Rain or snow starting or easing in the next hour, and outdoor air quality from AirNow or Open-Meteo's model
- Active National Weather Service alerts for the selected station, with a page listing them all
- Daily Forecast page for the selected station, with hourly detail, descriptions, sun and moon times, and the NWS forecasters' discussion
- Maps page: a zoomable US map of radar, precipitation type, temperature, wind, clouds, lightning with warnings or snow depth, or outlooks for 3-day precipitation, winter storm impacts, severe storms, hurricanes (while one is active) and smoke
- Temperature Forecast: side-by-side lows and highs from each source for the next 16 days, with a consensus column, and how Open-Meteo's models did at the station over the last week
- Orange for 6°F or more above normal, blue for 6°F or more below, against normals from the nearest official NWS climate site, or else the nearest climate station
- Storm Forecast: each source's snow, rain, strongest gust and snow depth for one storm's dates across several towns, with averages, timing, reports, alerts and an outage risk guide
- Find a station by ZIP code or ID and keep it in that browser
- Star a station to make it your default in that browser
- Several Ambient Weather stations, from one or more accounts, each with its own name and ZIP code, and a Rename button that names any station in that browser
- Settings for °F/°C and Auto, Light and Dark themes, with Auto following the device
- ZIP code search
- Station lookups and looked-up stations limited per address, to protect the shared Weather Underground allowance
- Usable on a phone, and as an Android app with a home screen widget, alert notifications, the temperature in the status bar, a morning summary, pull to refresh, Use my location in setup, settings export and import (also in place of first-time setup), and Material You colours
- A customizable Wear OS watch face showing your default station's weather, fed by the Android app

## Forecast sources

The Temperature Forecast and Storm Forecast tables use the same short names, set once in `Weather.Core/Models/SourceColumns.cs`. Hovering over a name shows the full source.

| Column | Source | Days | Needs a key |
|---|---|---|---|
| ECMWF | [Open-Meteo](https://open-meteo.com/), ECMWF IFS | About 15 | No |
| AIFS | [Open-Meteo](https://open-meteo.com/), ECMWF AIFS | About 15 | No |
| GFS | [Open-Meteo](https://open-meteo.com/), NOAA GFS | 16 | No |
| NBM | [Open-Meteo](https://open-meteo.com/), National Blend of Models, US only | About 11 | No |
| HRRR | [Open-Meteo](https://open-meteo.com/), NOAA HRRR, US only | About 2 | No |
| GEM | [Open-Meteo](https://open-meteo.com/), Environment Canada GEM | About 10 | No |
| HRDPS | [Open-Meteo](https://open-meteo.com/), Environment Canada HRDPS, northern US only | About 2 | No |
| ICON | [Open-Meteo](https://open-meteo.com/), DWD ICON | About 7 | No |
| UKMO | [Open-Meteo](https://open-meteo.com/), UK Met Office | About 7 | No |
| JMA | [Open-Meteo](https://open-meteo.com/), Japan Meteorological Agency | About 10 | No |
| MF | [Open-Meteo](https://open-meteo.com/), Météo-France ARPEGE | About 4 | No |
| CMA | [Open-Meteo](https://open-meteo.com/), CMA GRAPES | About 5 | No |
| WN | [Open-Meteo](https://open-meteo.com/), Google WeatherNext 2 ensemble mean | About 14 | No |
| NCM-C | [NewsCenter Maine](https://www.newscentermaine.com/10-day), Portland 10-Day | 10 | No |
| NCM-I | [NewsCenter Maine](https://www.newscentermaine.com/10-day), Bangor 10-Day | 10 | No |
| WU | Weather Underground | 6 | Yes, a personal weather station key |
| NWS | [National Weather Service](https://www.weather.gov/documentation/services-web-api) | About 7 | No |
| MET | [MET Norway Locationforecast](https://api.met.no/weatherapi/locationforecast/2.0/documentation), hourly then 6-hourly | About 9 | No, but an app name and contact (`MetNorway:UserAgent`) |
| PW | [Pirate Weather](https://pirateweather.net/) | 7 | Yes, free |
| VC | [Visual Crossing](https://www.visualcrossing.com/weather-api/) | 2 without a key, 15 with one | Optional, free |
| TMRW | [Tomorrow.io](https://www.tomorrow.io/weather-api/) | 5 | Yes, free |

MET, PW, VC and TMRW are read once per location for both tables. Their Storm Forecast rows have snow, rain and gusts, except MET, which has rain only. Without a key, Visual Crossing still gives storm totals for 15 days.

The Storm Forecast page also uses WAPI ([WeatherAPI.com](https://www.weatherapi.com/), 3 days on the free plan, needs a key), and has manual rows for NCM, WMTW and WGME, whose snow totals are only published as map images. Its reports come from NWS Local Storm Reports via the [Iowa Environmental Mesonet](https://mesonet.agron.iastate.edu/).

The Station page's next-hour line uses Open-Meteo's 15-minute forecast, its outdoor air uses [AirNow](https://docs.airnowapi.org/) (needs a free key) or [Open-Meteo's air quality model](https://open-meteo.com/en/docs/air-quality-api), its aurora line uses NOAA's [Space Weather Prediction Center](https://www.swpc.noaa.gov/), and its river levels come from the NWS [National Water Prediction Service](https://water.noaa.gov/). Only AirNow needs a key.

Normal lows and highs, and the almanac's records, come from [ACIS](https://www.rcc-acis.org/). Moon data comes from the [U.S. Naval Observatory](https://aa.usno.navy.mil/data/api), tides from [NOAA Tides and Currents](https://tidesandcurrents.noaa.gov/), and ZIP codes are looked up with [Zippopotam](https://www.zippopotam.us/). None of them need a key.

The Temperature Forecast's "How the models have done" card uses Open-Meteo's [Previous Runs API](https://open-meteo.com/en/docs/previous-runs-api), which keeps each model's past forecasts, so it needs no key and nothing is stored here.

Cells stay blank past the end of a source's range. The NCM columns only appear for Maine ZIP codes. If a source fails, its column shows an error and the rest of the table still loads.

## Getting started

You'll need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Node.js](https://nodejs.org/).

1. Trust the .NET development certificate. You only need to do this once.

   ```bash
   dotnet dev-certs https --trust
   ```

2. Add your Weather Underground key. Without one, the WU column shows "needs key", the Daily Forecast comes entirely from Open-Meteo, and everything else still works.

   ```bash
   dotnet user-secrets set "Weather:WeatherUnderground:ApiKey" "YOUR_KEY" --project Weather.Server
   ```

   Optionally, add a [WeatherAPI.com](https://www.weatherapi.com/) key for its Storm Forecast row the same way, as `Weather:WeatherApi:ApiKey`, and an [AirNow](https://docs.airnowapi.org/) key for measured outdoor air quality as `Weather:AirNow:ApiKey`. Without AirNow, the Station page shows Open-Meteo's modelled air quality.

   For more forecast columns, add [Pirate Weather](https://pirateweather.net/) (`Weather:PirateWeather:ApiKey`), [Tomorrow.io](https://www.tomorrow.io/weather-api/) (`Weather:TomorrowIo:ApiKey`) and, for 15 days instead of 2, [Visual Crossing](https://www.visualcrossing.com/weather-api/) (`Weather:VisualCrossing:ApiKey`) keys. MET Norway needs no key, but its terms ask each app to name itself with a contact, so its column waits for `Weather:MetNorway:UserAgent`, such as `WeatherTable/1.0 you@example.com`.

3. Create an API key and an application key on your [AmbientWeather.net account page](https://ambientweather.net/account), then add them. Without both, the station page asks for keys and the forecast table still works. Every station on the account appears; to name them, give them ZIP codes or add more accounts, see [Your Ambient Weather stations](#your-ambient-weather-stations).

   ```bash
   dotnet user-secrets set "Weather:AmbientWeather:ApiKey" "YOUR_API_KEY" --project Weather.Server
   ```

   ```bash
   dotnet user-secrets set "Weather:AmbientWeather:ApplicationKey" "YOUR_APPLICATION_KEY" --project Weather.Server
   ```

4. Start the app, then open https://localhost:54777.

   ```bash
   dotnet run --project Weather.Server --launch-profile https
   ```

You can also open `Weather.slnx` in Visual Studio and run `Weather.Server`.

## Hosting on TrueNAS

Each push to `master` builds a container image and publishes it to `ghcr.io/mhayes1983/weather:latest`.

1. If the GitHub package is private, make it public or add `ghcr.io` credentials under Apps > Configuration > Manage Container Registries on the NAS.
2. In TrueNAS, go to Apps > Discover Apps > Install via YAML and paste `deploy/truenas-compose.yaml`.
3. Replace the three key placeholders with your Weather Underground and Ambient Weather keys, on the NAS only. The WeatherAPI.com, AirNow and extra forecast keys, MET Norway's app name and contact, a second Ambient Weather account and station names and ZIP codes are optional and commented out.
4. Open `http://<nas-ip>:8085`.

To update, redeploy the app, which pulls the latest image. The site serves plain HTTP, and it accepts any Weather Underground station ID, which uses your shared API limit. Lookups and looked-up stations are limited per IP address, but ZIP codes on the Temperature and Storm Forecast tables aren't, and each new one uses the Weather Underground forecast. Keep it on your own network and use a VPN such as Tailscale for outside access.

## Daily Forecast

Shows 16 days for the station selected on the Station page, with its hourly forecast one click away. Your home station uses `DefaultLocation` unless it has a ZIP code of its own, other Ambient Weather stations use their ZIP code, and Weather Underground stations use the coordinates Weather Underground reports for them.

With a Weather Underground key, the first 6 days (sky, high, low, precipitation, wind and UV) and their written descriptions come from Weather Underground, for the station's coordinates. As on its own site, the high is the daytime's and the low is the night's after it, while later days run midnight to midnight. Its personal keys have no hourly forecast and no later days, so those and the sun times come from [Open-Meteo](https://open-meteo.com/), and a day's high or low can differ a little from its hours. Without a key, or when Weather Underground fails, Open-Meteo supplies every day. A station looked up as Open-Meteo for a ZIP code always uses Open-Meteo.

Other written descriptions and the forecasters' Area Forecast Discussion come from the [National Weather Service](https://www.weather.gov/documentation/services-web-api) for about 7 days, and moon data from the [U.S. Naval Observatory](https://aa.usno.navy.mil/data/api). None of these need a key.

## Almanac

Below the Station page's charts, the almanac has tabs for yesterday, today and tomorrow. Each compares the high, low, precipitation and snow (measured for yesterday, forecast for today and tomorrow, always midnight to midnight, so they can differ from the Daily Forecast's: Weather Underground's rain and snow run 7am to 7am, so the almanac uses Open-Meteo's) with the normal and record from the nearest official NWS climate site (an airport station with at least 50 years of records) within 40 miles, or else the nearest climate station that still reports and has at least 30 years of records, from [ACIS](https://www.rcc-acis.org/).

It also shows sunrise and sunset, hours of daylight, the change from the day before, and the total change since the last solstice (around June 21 or December 21). Sun times come from Open-Meteo, so they match the Daily Forecast, and the solstice total uses Open-Meteo's archive. Moon times and phase come from the U.S. Naval Observatory, and if it can't be reached only the moon is left out.

Near the coast it shows the morning and afternoon high and low tides, predicted by [NOAA Tides and Currents](https://tidesandcurrents.noaa.gov/) for the nearest tide station within 10 miles, in feet above mean lower low water. Inland stations show no tides.

## Weather alerts

Active National Weather Service watches, warnings and advisories for the selected station appear at the top of the Station page, collapsed and most severe first. Up to three show there, and **View all alerts** opens the full list. They use the same station location as the Daily Forecast and need no key.

The page only updates while it's open and alerts are cached for two minutes, so don't rely on it for safety warnings. If the check fails, the page says so rather than showing no alerts.

## Maps

The Maps page shows one map type at a time over an OpenStreetMap map, with Maine and Northeast buttons:

- **Radar:** NOAA/NWS base reflectivity, with a two-hour loop. Snow can look weaker than it is.
- **Precip type:** rain, snow, convective rain and hail from the same NOAA service. It has no sleet or freezing rain category.
- **Temperature:** the NWS forecast for the coming hours, not observed values.
- **Wind:** the latest measured wind at weather stations, from NOAA's surface observations. Each station is an arrow coloured by sustained speed, labelled in mph with any gust. The colour between stations is the site's own estimate from those nearby, because NOAA has no shaded wind map a browser can load. It's left clear where no station is near, and a station much windier than those around it, such as a mountain top, colours only its own arrow, with the map left clear around it.
- **Clouds:** GOES infrared satellite from NOAA nowCOAST.
- **Lightning & warnings:** strike density from nowCOAST, over the current NWS warnings, watches and advisories. Pointing at or tapping a shaded area names everything in effect there and when it ends, and the key lists the kinds in view with their colours.
- **Snow depth:** the NOHRSC snow analysis, updated about daily.

Outlooks, each with a key read from the service's own legend:

- **Rain & snow, 3 days:** the WPC quantitative precipitation forecast for days 1 to 3, as water.
- **Winter storms:** the WPC Winter Storm Severity Index for days 1 to 3. NDFD snowfall, which was planned, isn't published as a map service, so this takes its place.
- **Severe storms:** the SPC day 1 categorical convective outlook.
- **Hurricanes:** NHC forecast cones, tracks, points and watches and warnings. The button appears only when one identify call finds an active cone.
- **Smoke:** NOAA's near-surface smoke forecast for the current hour.

The browser loads these images, and the wind reports, directly from NOAA and OpenStreetMap, so the page needs no key and no server code.

At 720px and below the map fills the screen: a button on the map, named for the type shown, opens the map types, and the time slider, area buttons and Play sit over its bottom edge.

## Storm Forecast

Compares each source's forecast for one storm's dates across several towns, starting with those in `SnowTowns`. A toggle switches between four views: Snow, Rain (liquid, including melted snow), Wind (strongest gust) and Depth (modelled snow on the ground). Each has averages with the sources' spread, and all but Depth have manual rows for TV outlets, each source's storm timing, measured reports and the towns' alerts for that view. Snow adds NWS ice, a snow-to-liquid ratio and a mixed-precipitation flag, and an outage risk badge shows in every view.

TV outlets publish their totals only as map images, so their rows are typed in and kept in that browser. Selecting a source in Storm timing, or a model in Depth, opens its forecast period by period for one town. The page loads only when you press Go, which fetches every view at once, and its address then holds the dates, towns and view, so it can be shared. At 720px and below, Go folds the dates and towns into a one-line summary with **Edit dates and towns**, and the view toggle stays pinned at the top. Each view's notes fold under an **About** heading.

## Your Ambient Weather stations

Every device on your Ambient Weather account appears in the station dropdown. The first is the home station and keeps the `home` ID; the others get an ID such as `amb-1a2b3c4d5e6f`, worked out from the device and the account's API key, so it stays the same without revealing the MAC address. Replacing an account's API key changes its devices' IDs, so browsers lose their default and Rename names for those stations, and the Android app forgets their names, ZIP codes and home choice until you set them again. For devices on another account, add its keys under `AmbientWeather:Accounts`. Each account has its own one-request-a-second limit, and one call reads every device on it.

Name and place each device under `AmbientWeather:Stations`, matched by its MAC address:

```json
"AmbientWeather": {
  "Stations": [
    { "MacAddress": "00:0E:C6:AA:BB:CC", "Name": "Home station", "Home": true },
    { "MacAddress": "00:0E:C6:DD:EE:FF", "Name": "Camp station", "Zip": "04970" }
  ]
}
```

A device's ZIP code sets where its forecast, alerts and almanac come from. Home uses `DefaultLocation` unless it has one, and another device without a ZIP code shows its readings only. Without a `Name`, a device uses its name on Ambient Weather; home is listed as `AmbientWeather:Name` (Home station) but its page is headed by its Ambient name, as before. With `HomeStationSource` set to `OpenMeteo`, every Ambient device is listed as a station of its own. `Hidden` leaves a device out. Anyone can also press **Rename** under **Change station** to give a station a name that's kept only in that browser.

## Other weather stations

The station page has a dropdown for other Weather Underground stations, listed under `Stations` in `Weather.Server/appsettings.json`. Each entry has a case-sensitive `Id` and a `Name`. They use your Weather Underground key, and your own stations stay on Ambient Weather, which updates faster and reports more.

Other stations are fetched only while selected, and results are cached so they don't use up the key's limits, reported as 1,500 calls a day and 30 a minute. Readings a station doesn't report are left out, and its charts cover the current day rather than the last 24 hours.

Type a ZIP code or Weather Underground station ID into **Find a station** to add one. A ZIP code picks the closest station that has reported in the last hour and is sending a temperature. Added stations stay in that browser's dropdown, and the ✕ button removes one. The list holds 20 stations, and when it's full you need to remove one before adding another.

To protect the shared Weather Underground limit, the site allows each address 10 lookups and 30 new looked-up stations an hour (`RateLimits`). A station counts once an hour however often its pages are opened, and configured, Ambient Weather and Open-Meteo stations never count, nor do Open-Meteo lookups. Over a limit, the page says how long to wait. Addresses are told apart by IP (an IPv6 address by its /64), so a reverse proxy in front of the site, or a Docker setup that hides client addresses, would put everyone under one limit.

Select a station and click its star to make it your default. It then opens on every visit to the site in that browser, and it's saved only in that browser, with no accounts or server storage. Clicking the star again goes back to the home station.

## Project structure

| Folder | Purpose |
|---|---|
| `Weather.Core` | Forecast sources, averages, highlighting and caching, in a library shared by the server and the Android app |
| `Weather.Core.Tests` | Unit tests |
| `Weather.Server` | ASP.NET Core API, which also serves the website |
| `Weather.Android` | .NET MAUI app that runs `Weather.Core` on the phone and hosts the website's client, with its own `Weather.Android.slnx` |
| `Weather.Watch` | Wear OS app that supplies the weather the phone app sends to watch faces |
| `Weather.WatchFace` | The watch face, in Watch Face Format XML with no code, built by its `build.ps1` |
| `weather.client` | React and TypeScript website |

## Settings

These are in the `Weather` section of `Weather.Server/appsettings.json`:

| Setting | Default | Purpose |
|---|---|---|
| `DefaultLocation` | Topsham, ME | Location used when no ZIP code is given |
| `AboveAverageF` | 6 | Degrees above average that turn a cell orange |
| `BelowAverageF` | 6 | Degrees below average that turn a cell blue |
| `ForecastDays` | 16 | Number of days in the forecasts |
| `SourceTimeoutSeconds` | 15 | How long to wait for each source |
| `FreeSourceCacheMinutes` | 60 | How long to keep results from sources without a key |
| `ErrorRetryMinutes` | 5 | How long to wait before retrying a failed source |
| `AlertCacheMinutes` | 2 | How long to keep a station's alerts |
| `AlertErrorRetrySeconds` | 30 | How long to wait before asking NWS again after a failed alert check |
| `RateLimits:LookupsPerWindow` | 10 | Station lookups each IP address may make per window |
| `RateLimits:NewStationsPerWindow` | 30 | Looked-up Weather Underground stations each IP address may open per window, each counted once |
| `RateLimits:WindowMinutes` | 60 | The window, in minutes. `RateLimits:Enabled` false turns the limits off |
| `WeekHistoryTimeoutSeconds` | 60 | How long to wait for a station's 7-day history, which for Ambient Weather is about 7 calls at one a second |
| `WeatherUnderground:CacheMinutes` | 60 | How long to keep Weather Underground results |
| `WeatherApi:ForecastDays` | 3 | Days WeatherAPI.com forecasts on its free plan |
| `WeatherApi:CacheMinutes` | 60 | How long to keep WeatherAPI.com results |
| `AirNow:ApiKey` | none | AirNow key for measured outdoor air quality; keep it in user-secrets |
| `AirNow:CacheMinutes` | 60 | How long to keep AirNow results |
| `MetNorway:UserAgent` | none | An app name and contact for MET Norway, which its terms require. Its column says "Needs setup" until it's set |
| `MetNorway:CacheMinutes` | 60 | How long to keep MET Norway results |
| `PirateWeather:ApiKey` | none | Pirate Weather key; keep it in user-secrets |
| `VisualCrossing:ApiKey` | none | Optional Visual Crossing key, for hourly detail on all 15 days; keep it in user-secrets |
| `TomorrowIo:ApiKey` | none | Tomorrow.io key; keep it in user-secrets |
| `PirateWeather:CacheMinutes`, `VisualCrossing:CacheMinutes`, `TomorrowIo:CacheMinutes` | 60 | How long to keep each one's results. Each call serves both tables |
| `SnowTowns` | See file | Towns the Storm Forecast page starts with, in column order |
| `AmbientWeather:MacAddress` | None | Device to use as the home station. Otherwise the first account's first device is home |
| `AmbientWeather:Accounts` | None | More Ambient Weather accounts, each with an `ApiKey` and `ApplicationKey`. Every device on every account is shown |
| `AmbientWeather:Stations` | None | Settings for devices, matched by `MacAddress` or `DeviceId` (the station ID shown for it): `Name`, `Zip` for its forecast, alerts and almanac, `Hidden`, and `Home`. Their order sets the dropdown's order |
| `AmbientWeather:DiscoveryCacheMinutes` | 60 | How long to keep the list of devices on the accounts |
| `AmbientWeather:CurrentCacheSeconds` | 60 | How long to keep current station readings |
| `AmbientWeather:HistoryCacheMinutes` | 5 | How long to keep the 24-hour station history |
| `AmbientWeather:Name` | Home station | Name of the home station, unless a `Stations` entry with `Home` names it |
| `AmbientWeather:OfflineAfterMinutes` | 15 | Age of the latest reading before an Ambient Weather station shows as offline |
| `AmbientWeather:RequestSpacingMilliseconds` | 1100 | Minimum gap between requests on one Ambient Weather account |
| `WeatherUndergroundStations:CurrentCacheMinutes` | 5 | How long to keep another station's current readings |
| `WeatherUndergroundStations:HistoryCacheMinutes` | 15 | How long to keep another station's history |
| `WeatherUndergroundStations:OfflineAfterMinutes` | 30 | Age of the latest reading before another station shows as offline |
| `OpenMeteoStations:CurrentCacheMinutes` | 15 | How long to keep a modelled station's current values |
| `OpenMeteoStations:HistoryCacheMinutes` | 60 | How long to keep a modelled station's history |
| `OpenMeteoStations:OfflineAfterMinutes` | 180 | Age of the latest value before a modelled station shows as offline |
| `OpenMeteoStations:SkyTimeoutMilliseconds` | 3000 | How long a station page waits for Open-Meteo's sky conditions |
| `Stations` | See file | Weather Underground stations in the dropdown, each with an `Id`, `Name` and optional `Zip` for the Temperature Forecast |

The Temperature Forecast's ZIP box starts on the current station's ZIP. Its fallback is set separately, in `weather.client/src/pages/ForecastPage.tsx`.

## Development

Run the tests:

```bash
dotnet test Weather.Core.Tests/Weather.Core.Tests.csproj
```

Build, lint and test the website from `weather.client`:

```bash
npm run build
npm run lint
npm test
```

To add a forecast source, implement `IForecastSource` in `Weather.Core/Sources` with a column from `SourceColumns`, register it in `ServiceCollectionExtensions.cs`, and add it to the Help and Privacy pages and `sourceDescriptions.ts`. The new column then appears in the table automatically. `.claude/CLAUDE.md` has the full checklist.

## Android app

`Weather.Android` runs `Weather.Core` on the phone, with no server, and shows the website's client built with `--mode app`. Setup asks for a ZIP code and optional Weather Underground, Ambient Weather, WeatherAPI.com, AirNow, Pirate Weather, Visual Crossing and Tomorrow.io keys and MET Norway's app name and contact, which stay on the phone. Anything you skip uses Open-Meteo instead. Setup takes keys for any number of Ambient Weather accounts, then **Find my stations** lists their devices to name, give a ZIP code, show or hide, and choose the home station. **Use my location** fills in the ZIP code: it asks for approximate location once, and Android's geocoder turns it into a ZIP code. The location isn't kept, and because it's approximate it can land in a neighbouring ZIP code near a boundary, so check the one it fills in. To find the nearest Weather Underground station, search that ZIP code under **Change station**.

The app's pages are in a bar along the bottom (Station, Daily, Maps, Temps and Storm), in place of the site's menu, and the gear in the top bar opens a Settings page with sections for Display (theme and °F/°C), Notifications, Watch, Backup, Data & keys, Updates and About (Help, Terms, Privacy and the version).

A home screen widget shows the default station's temperature and sky, today's high and low and the time of the reading, and opens the app when tapped. The **Notifications** section of Settings has three switches, all off at first and all for the default station:

- **Alert notifications** posts each new NWS alert once. An update of an alert already shown stays quiet, while an upgrade, such as a watch becoming a warning, notifies.
- **Temperature in status bar** shows the temperature with °F or °C in the status bar as a silent notification, with today's high and low and the time read when pulled down.
- **Morning summary** posts today's sky, high and low, any snow or likely precipitation, and the alerts, around a time you choose (7:00 at first).

The widget, alerts and status bar follow the default station, any name you give it and the °F/°C setting. While any of them is in use, WorkManager refreshes every 15 minutes, or 30 for a Weather Underground station because of its shared quota, only with a network connection. A failed refresh keeps the last values and their time, and posts nothing, so it never looks like "no alerts". The morning summary is its own daily job, timed in the phone's time zone so a clock change doesn't move it. A failed forecast or alert check is tried again about 3 and 9 minutes later, after the app's short cache of the failure has expired. After that it posts what it has: an earlier forecast for today if the app has one, saying so, and "Alerts couldn't be checked" rather than leaving alerts out. Only those few values, the alert IDs already shown and the three settings are kept, in the app's preferences.

**Export settings**, in the **Backup** section, asks for a password (8 characters or more, typed twice) and saves a file encrypted with it (AES-256-GCM, with the key from PBKDF2-SHA256) to Downloads (Android 10 and later) with your stations, the names you've given them, the default station, card and chart layouts, storm towns and manual rows, theme, unit, setup's ZIP code and station choices, and the Notifications, Watch and update notification settings. The watch face's own choices (colour theme, clock, arcs and boxes) are made and kept on the watch, so the file doesn't have them. It holds the keys too (the Ambient Weather accounts and MET Norway's User-Agent with them), so another phone, or this one after a reinstall, is set up in one step; they're read and written by the app itself and never reach the page. The password isn't kept, so a forgotten one can't be recovered. **Import settings** asks for the password, then reads the file back, checking all of it before anything changes. The file's keys replace the phone's, a key it doesn't have stays, and its Ambient Weather accounts are added to the phone's, which stay as they are. Every file is encrypted; one without a password is refused. On a phone that isn't set up yet, the first step of setup offers **Import a settings file**, which replaces the rest of the steps. A file with no setup in it can only be imported on a phone that has been set up. If the phone can't save the keys, the ones already written are put back and nothing else changes. Ambient Weather device IDs come from each account's key, so the file's station names, ZIP codes and home choice apply only to devices on the same account. The phone's own settings for its other devices stay, and another account's home choice never replaces this phone's.

On Android 12 and later, the Auto theme takes its colours from the wallpaper (Material You): the background, cards, borders, text and switches. Light and Dark keep the app's own colours, as does the website.

Pulling down from the top of the Station, Daily Forecast and Alerts pages loads them again. That gets any reading newer than a minute and checks alerts again after two minutes, but forecasts keep the copy the app already has (up to an hour), as they do on the site, so pulling doesn't spend extra calls on them. The Temperature and Storm Forecast tables don't take part, because reloading would drop what **Go** loaded.

The **Updates** section of Settings updates the app from this repository's GitHub releases. **Check for updates** compares the latest release with the installed version, and **Download and install** downloads its phone APK, checks its size, SHA-256 and signing certificate, and opens Android's installer. Android asks the person to allow installs from the app the first time, and to confirm each one. Setup and keys stay. **Notify me about new versions**, off at first, checks once a day and notifies once for each version, without downloading anything. It works from version 3.2, so an older copy has to be updated by hand once. A copy built on a computer has a different signing key, so it can't be updated this way, and the watch app and face are still installed with `adb`.

With the phone attached by USB:

```bash
dotnet build Weather.Android/Weather.Android.csproj -t:Run -f net10.0-android
```

To release a version, raise `ApplicationDisplayVersion` and `ApplicationVersion` in `Weather.Android.csproj`, which the watch app and face use too. When that reaches `master`, `.github/workflows/android-release.yml` builds the signed phone app, watch app and watch face and publishes them as an `android-v{version}` release. A local build is signed with that machine's debug key, so it can't update a released APK, or the other way round. Installed copies look for that tag, the file name `personal-weather-phone.apk` and the same signing key, so changing any of them stops the app updating itself.

### Watch face

The Personal Weather watch face is for Wear OS 5 and later, and laid out for a round watch such as the Pixel Watch. It shows the date and time, the default station's sky, temperature, and today's high and low, four forecast columns, unread notifications, three boxes, and arcs for steps and the watch's battery. Its editor on the watch has eight colours, bold, regular or light digits, seconds, each arc on or off, and what the three boxes show (sunrise and sunset, the next event and heart rate at first).

Two apps go on the watch. Watch Face Format faces can't hold code, so the face (`Weather.WatchFace`) gets its weather from the watch app (`Weather.Watch`), and that gets it from the phone app. The phone does all the fetching, so no keys, ZIP code or coordinates go to the watch.

1. On the phone, open Settings and turn on **Send weather to watch**. **Columns show** switches the four columns between the next hours and the next days.
2. Install the watch app, then the watch face, on the watch.
3. Hold a finger on the watch's face, add Personal Weather, and use its edit button to change it.

The phone sends the weather every 15 minutes, or 30 for a Weather Underground station. The watch keeps the last reading, 24 hours and 6 days, so the columns keep moving while the phone is out of range, but a reading more than 2 hours old is no longer shown. Tapping the weather shows the station and when it was read, and can ask the phone to refresh.

**The phone app, watch app and face must come from the same place**, either all from one GitHub release or all built on one machine, because the phone and watch only share data when their signing keys match. Changing from one to the other means uninstalling, which erases the phone app's setup and keys, so export your settings first.

Either way needs `adb`, from the Android SDK. On the watch, turn on Developer options and **Wireless debugging**, on the same Wi-Fi as the computer. Its **Pair new device** shows the address and code for `adb pair`; then use `adb connect` with the address on the Wireless debugging screen.

For a GitHub release, install the two watch files with `adb -s <watch> install -r`, the watch app first. To build both on Windows and install them:

```powershell
.\install-watch.ps1
```

## API

`GET /api/forecast?zip=04086`

The `zip` value is optional and defaults to Topsham. All temperatures are in °F. It returns 400 for a badly formatted ZIP code and 404 for one that doesn't exist.

`GET /api/daily-forecast?station=KMESCARB113`

Returns the station's 16-day forecast. `weatherUnderground` is true on each day whose high and low come from Weather Underground. The `station` value is optional and defaults to your home station. It returns 404 for a badly formed station ID.

`GET /api/daily-forecast/2026-11-02?station=KMESCARB113`

Returns one day's hourly forecast, description, sun and moon data, and the previous and next days that can be opened. `dayFromWeatherUnderground` and `nightFromWeatherUnderground` say whether each description is Weather Underground's rather than the National Weather Service's. It returns 404 when that day isn't in the forecast or has no hourly data, and 503 when the forecast can't be loaded. Times are the station's local time.

`GET /api/alerts?station=KMESCARB113`

Returns the station's active alerts, most severe first. The `station` value is optional and defaults to your home station. It returns 404 for a badly formed station ID.

`GET /api/discussion?station=KMESCARB113`

Returns the NWS Area Forecast Discussion for the station's forecast office, or none when it can't be loaded. It returns 404 for a badly formed station ID.

`GET /api/accuracy?station=KMESCARB113`

Returns how each Open-Meteo model's morning lows and afternoon highs, forecast 1 to 3 and 4 to 7 days ahead, compared with the station's readings, taken once an hour, over up to the last 7 whole days: the mean error in °F and its bias (above 0 is warm). `dates` lists the days scored. Weather Underground's history reaches back only 7 days, so its oldest day is often left out. It uses Open-Meteo's Previous Runs API and the station's history, so a modelled station or one without a week of history returns an error status. It returns 404 for a badly formed station ID.

`GET /api/nowcast?station=KMESCARB113`

Returns whether rain or snow starts, eases or continues in the next hour (`kind`: None, Starting, Stopping or Continuing), what and how heavy, and when, in local time with its offset. From Open-Meteo's 15-minute forecast.

`GET /api/air?station=KMESCARB113`

Returns the outdoor US AQI, its category and main pollutant, from AirNow when a key is set and a monitor reports for the area, otherwise from Open-Meteo's model (`modelled` true), plus Open-Meteo's next 24 hours and AirNow's forecast by date.

`GET /api/aurora?station=KMESCARB113`

Returns tonight's highest forecast Kp (8pm to 4am local solar time), the Kp the station's magnetic latitude usually needs to see the aurora on the horizon, whether that's reached, and at night OVATION's chance in view, from NOAA SWPC.

`GET /api/rivers?station=KMESCARB113`

Returns up to three NWS river gauges within 25 miles, nearest first: level, flow, flood category, flood stages and the highest forecast point still to come, with distances but never coordinates. From the National Water Prediction Service.

Each of these four returns 404 for a badly formed station ID, and an error status when it can't be loaded, which the page hides.

`GET /api/almanac?station=KMESCARB113`

Returns yesterday, today and tomorrow, each with the high, low, precipitation and snow against the normal and record, sun and moon times, daylight, and tides where there's a station nearby. It names the climate and tide stations so the page can credit them. It returns 404 for a badly formed station ID.

`GET /api/stations/lookup?q=04086`

Finds a station by ZIP code or ID. It returns 400 for a badly formed value, 404 when nothing has reported in the last hour, and 503 when Weather Underground can't be reached or no key is set.

On the site, this and any endpoint naming a looked-up Weather Underground station (`id` or `station`) return 429 with `Retry-After` and a problem detail once an address passes its limit (see Settings). The app has no limits.

`GET /api/stations/lookup?q=04086&source=open-meteo`

Returns an Open-Meteo station for a ZIP code, with an ID such as `om-04086`. It needs no key and makes no Weather Underground calls. It returns 400 for a badly formed ZIP code, 404 for an unknown one, and 503 when the ZIP code can't be checked.

`GET /api/stations`

Lists the stations for the dropdown: your home station, then any other Ambient Weather devices (IDs such as `amb-1a2b3c4d5e6f`), then the configured Weather Underground stations. It never includes MAC addresses, keys or coordinates. It returns 503 while an Ambient Weather account can't be read and has no earlier list, rather than a shorter list that would look like stations had gone.

`GET /api/station?id=KMESCARB113`

Returns a station's current readings and history. The `id` value is optional and defaults to your home station. All temperatures are in °F. It returns 404 for a badly formed station ID.

`modelled` is true when the values come from Open-Meteo rather than a station, and `historyMaxGapMinutes` is the longest gap between history points that charts should join. `sky` holds Open-Meteo's `conditions` and `icon` for the station's location, or null when they aren't available. `derived` holds the wet bulb, estimated cloud base and degree days, or null when the station isn't reporting.

`GET /api/station/history?id=KMESCARB113`

Returns a station's last 7 days: 5-minute readings for Ambient Weather, hourly for Weather Underground and Open-Meteo. It's separate so the page's minute refresh stays small, and returns 404 for a badly formed station ID.

`GET /api/snow/towns`

Lists the Storm Forecast's starting towns.

`GET /api/snow?zips=04086,04101&start=2026-11-12&end=2026-11-13`

Returns each source's snow, rain, wind and depth for those towns and dates. `GET /api/snow/hourly?zip=04086&start=…&end=…` returns every source's forecast periods for one town, `GET /api/snow/reports?zips=…&start=…&end=…` the reports near each town, and `GET /api/snow/alerts?zips=…` the towns' active alerts. Each returns 400 for badly formed towns or dates.

## Planned

Ideas not yet built, roughly grouped. Effort is S (under a day), M (a few days) or L (a week or more). Endpoints and limits for the new APIs haven't been checked yet and need checking before each is built.

### From data already fetched

- A measured sky from a station's solar sensor. Tried in version 2 and removed: the home station's sensor never read more than about half of a clear sky, even at midday in December, so a fixed clear-sky threshold called sunny days Cloudy. It would need calibrating to each sensor (M)

### Android app

- Notifications when station readings cross thresholds: frost, gusts, rain starting, lightning, leaks, low batteries (M)
- App shortcuts to Maps, Daily and Storm (S)

### Site

- Installable site (PWA), which needs HTTPS in front of the TrueNAS container (S)

## Data use

Open-Meteo's free API is for non-commercial use, and its data is licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/), so the website credits it. Weather Underground data is limited to personal, non-commercial use. A public or commercial version of this site would need a different arrangement. The NewsCenter Maine columns read the station's web page, so a redesign of that page could break them.

## License

The code is released under the [MIT License](LICENSE). It covers the code only, not the weather data: each data source keeps its own terms, described under [Data use](#data-use), and anyone running the site with their own keys must follow them.
