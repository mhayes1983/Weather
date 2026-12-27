import RouteLink from '../components/RouteLink';
import type { Route } from '../useRoute';

interface HelpPageProps {
    onNavigate: (route: Route) => void;
}

function HelpPage({ onNavigate }: HelpPageProps) {
    return (
        <main className="prose">
            <header>
                <h1>Help &amp; About</h1>
            </header>

            <p>
                This site shows live readings from a home weather station alongside forecasts, alerts and radar. It starts
                on Topsham, Maine, and you can look up other stations and any US ZIP code.
            </p>

            <h2>Station</h2>
            <p>
                The <RouteLink route="/" onNavigate={onNavigate}>Station</RouteLink> page shows current conditions and charts
                of recent readings, and refreshes every minute. Charts cover the last 24 hours for Ambient Weather and modelled stations and the
                current day for Weather Underground stations. Readings a station doesn't report are left out, and add-on sensors such as
                extra thermometers, soil probes, air quality monitors, lightning detectors and leak sensors appear only when
                the station has them. The Temperature card shows the highest and lowest readings over the same period as the
                charts, with the time of each, and the pressure trend is the change over the last 3 hours: steady is under
                0.02 inHg, and rapid is 0.06 inHg or more. Select a card's or chart's title to collapse or expand it, and drag its ⠿ handle (or focus it and
                use the arrow keys) to move it. The Almanac and Outdoor air cards collapse the same way but stay where they are. Your layout is saved in this browser and applies to every station. The description of the sky beside the temperature is modelled by Open-Meteo for
                the station's area, so it can occasionally differ from what the station measures.
            </p>
            <p>
                Some readings are worked out from the others. Wet bulb is the temperature the air can cool to by evaporation. The cloud base is an estimate
                for fair-weather cumulus, 1,000 feet for every 4.4°F between the temperature and the dew point. Heating and cooling degree days compare
                the middle of the high and low with 65°F, and growing degree days, from May to September, compare it with 50°F, capping the high at
                86°F. They cover the charts' period, so they're a guide rather than an official daily count. Press <strong>7 days</strong> above the
                charts to see the last week; it loads only when pressed, and the page starts on the shorter range each visit.
            </p>
            <p>
                Every station on each Ambient Weather account appears in the station list, with the first as the home station.
                Each can have its own name and ZIP code, which sets where its forecast, alerts and almanac come from; a station
                other than home without a ZIP code shows readings only. Under <strong>Change station</strong>,{' '}
                <strong>Rename</strong> gives the selected station a name of your own, such as Camp station. That name is saved
                only in this browser, and <strong>Use station name</strong> goes back to the original. Replacing an Ambient
                Weather key gives that account's stations new IDs, so a default or name you gave them needs setting again.
            </p>
            <p>
                When the National Weather Service has active alerts for the station's area, they appear at the top of the
                page. If alerts can't be checked, the page says so. That doesn't mean there are no alerts.
            </p>
            <p>
                Below the charts, the almanac compares the high, low, precipitation and snow with the average and record
                for the date. It opens on today, and its tabs switch to yesterday, which shows what was measured, or
                tomorrow, which shows the forecast like today. Its values run midnight to midnight, like the averages
                and records, so they can differ from the Daily Forecast's. Weather Underground's rain and snow run 7am to 7am, so the
                almanac uses Open-Meteo's. The line under the table says how far that day's high
                and low are above or below average. The average, record and actual come from the nearest
                official National Weather Service climate site (an airport station with at least 50 years of records)
                within 40 miles, or else the nearest climate station that still reports and has at least 30 years of
                records, so they can differ from the
                station's own readings. Temperature Forecast uses the same station for its averages. A dash means that
                value isn't available, and amounts the station only reported as part of a several-day total aren't
                shown as one day's. Each tab also shows that date's sunrise, sunset, hours of daylight, how much longer or
                shorter that is than the day before, and the total change since the last solstice (around June 21, when
                days start getting shorter, or December 21, when they start getting longer), then moonrise, moonset and moon phase. Near the coast it also shows
                the morning and afternoon high and low tides, predicted for the nearest NOAA tide station within 10 miles.
            </p>
            <p>
                The almanac also lists up to three National Weather Service river gauges within 25 miles: each one's level, flow,
                whether it's in flood, the highest point in the NWS river forecast and its flood stage. On today's tab a line
                appears when the aurora might be seen: when NOAA's forecast Kp for tonight (8pm to 4am) reaches the level that
                usually brings it to your horizon, or at night when NOAA's model gives it at least a 10% chance in view. Both
                are rough guides; clouds and lights matter as much.
            </p>
            <p>
                Under the alerts, a line says when rain or snow is expected to start or ease in the next hour, from Open-Meteo's
                15-minute forecast; it's hidden when none is expected. Below the almanac, <strong>Outdoor air</strong> shows the
                US Air Quality Index and its main pollutant, from the nearest AirNow monitors when an AirNow key is set, or
                otherwise Open-Meteo's model, which says it's modelled, with the worst of the next 24 hours and AirNow's forecast.
                It's separate from any indoor air sensor the station has. Each of these hides itself if it can't be loaded.
            </p>

            <h2>Choosing a station</h2>
            <p>Press <strong>Change station</strong> on the Station or Daily Forecast page. Both pages use the same station.</p>
            <ul>
                <li>Use the <strong>Station</strong> list to switch stations.</li>
                <li>To add one, enter a ZIP code or Weather Underground station ID under <strong>Find a station</strong>. A ZIP finds the nearest station that is reporting.</li>
                <li>Or enter a ZIP code and press <strong>Use Open-Meteo for this ZIP</strong>. This shows modelled estimates for that area rather than readings from a station.</li>
                <li>Added stations stay in your list, which holds up to 20. Select one and press <strong>✕</strong> to remove it.</li>
                <li>
                    To share Weather Underground's limits fairly, the site allows 10 lookups and 30 new stations an hour from
                    each address. A station you've opened keeps working, and the page says how long to wait.
                </li>
                <li>Press the <strong>star</strong> to make the selected station your default, so every page starts there.</li>
            </ul>

            <h2>Daily Forecast</h2>
            <p>
                The <RouteLink route="/daily" onNavigate={onNavigate}>Daily Forecast</RouteLink> page shows 16 days for the
                selected station. Select a day to see its hourly forecast, sun and moon times, and a written description where
                one is available. With a Weather Underground key, the first 6 days and their descriptions come from Weather
                Underground, whose high is the daytime's and low is the night's after it, as on its own site. Later days, which
                run midnight to midnight, every hourly table and sun times come from Open-Meteo, so a day's high or low can
                differ a little from its hours. Without a key, or when Weather Underground can't be reached, Open-Meteo
                supplies every day. The National Weather Service writes any other descriptions, up to about 7 days. Late in the day, today's sky and icon describe the hours
                still to come, so a sunny afternoon after a cloudy morning shows as sunny, and after sunset they describe the night.
            </p>
            <p>
                Below the days, <strong>Forecasters' discussion</strong> opens the latest Area Forecast Discussion from the
                National Weather Service office for the station's area. It's the forecasters' own explanation of the
                weather pattern and how confident they are, written for other forecasters, so it uses technical terms. Its list
                of watches and warnings is left out, because alerts are checked separately. It's hidden when it can't be
                loaded.
            </p>
            <p>
                Precipitation amounts are the rain and melted snow combined. When snow is expected, its depth is shown
                separately, because it's usually several times the melted amount.
            </p>

            <h2>Maps</h2>
            <p>
                The <RouteLink route="/radar" onNavigate={onNavigate}>Maps</RouteLink> page shows a US weather map you can drag
                and zoom. The buttons above the map switch between one map type at a time, grouped into what's happening now and
                outlooks. On a phone the map fills the screen: the button at its top, named for the map shown, opens the map types, and the time
                slider, areas and Play sit along its bottom:
            </p>
            <ul>
                <li><strong>Radar</strong>: precipitation intensity. Snow can look weaker than it is.</li>
                <li><strong>Precip type</strong>: whether radar precipitation is snow, rain mixed with hail, or one of five kinds of rain, estimated from radar and model temperatures. Point at or tap a colour in its scale to see what it means. Sleet and freezing rain have no colour of their own.</li>
                <li><strong>Temperature</strong>: the National Weather Service forecast for the next few hours, not measured readings. It doesn't animate, and uses your °F or °C setting for its scale.</li>
                <li><strong>Wind</strong>: the latest wind measured at weather stations, and zooming in shows more of them. The colour between stations is this site's estimate from the ones nearby, left clear where none is near. A station much windier than those around it, such as a mountain top, colours only its own arrow, with the map left clear around it. Each arrow points the way the wind is blowing and is coloured by its sustained speed, with the speed in mph beside it and any gust after G, such as 14 G22. A dot with no number is calm. Point at or tap a station for its name, direction and the time of its reading. Zoomed in to show every station, you can also reach them with the Tab key. Zoomed far out on a large screen there can be too many stations to load, and the page says so. It doesn't animate.</li>
                <li><strong>Clouds</strong>: infrared satellite images, which work day and night.</li>
                <li><strong>Lightning &amp; warnings</strong>: lightning strikes in each 15 minutes, over current NWS warnings, watches and advisories. Point at or tap a shaded area to see everything in effect there and when it ends, in that area's own time. The key under the map lists the colours in view. Where several overlap, the most urgent one's colour shows.</li>
                <li><strong>Snow depth</strong>: snow on the ground, from the National Operational Hydrologic Remote Sensing Center's daily analysis.</li>
                <li><strong>Rain &amp; snow, 3 days</strong>: the Weather Prediction Center's forecast of total precipitation over the next 3 days, as water, so snow shows as the water it melts to, not its depth.</li>
                <li><strong>Winter storms</strong>: the Winter Storm Severity Index, which rates how disruptive snow and ice are expected to be over the next 3 days, allowing for what each area is used to.</li>
                <li><strong>Severe storms</strong>: the Storm Prediction Center's outlook for severe thunderstorms today, from marginal to high risk.</li>
                <li><strong>Hurricanes</strong>: the National Hurricane Center's forecast cones, tracks and coastal watches and warnings. It's offered only while a tropical storm or hurricane is active.</li>
                <li><strong>Smoke</strong>: NOAA's model forecast of wildfire smoke near the ground for this hour.</li>
            </ul>
            <p>
                Radar, precip type, wind, clouds and lightning are measured or scanned, apart from the colour between wind stations. Temperature is a forecast for the next few
                hours and snow depth an analysis, and everything under Outlooks is a forecast.
            </p>
            <p>
                Use the area buttons to jump to a region, <strong>Play</strong> to animate recent images, or the slider to pick a
                time. The map always starts on Radar. While a map is still loading, the one before stays up and a Loading badge shows over it.
            </p>

            <h2>Temperature Forecast</h2>
            <p>
                The <RouteLink route="/forecast" onNavigate={onNavigate}>Temperature Forecast</RouteLink> page puts daily lows and highs
                from several forecast sources side by side for any US ZIP code.
            </p>
            <ul>
                <li>Enter a ZIP code and press <strong>Go</strong> to load the table. The box starts on the current station's ZIP code.</li>
                <li>Each source has a Low and a High column. Use <strong>Show</strong> to hide either one.</li>
                <li>Sources go by short names, the same on the Storm Forecast page. Hover over a name, or press and hold it, to see what the source is.</li>
                <li>
                    The low is that morning's low, from 7pm the evening before to 9am, and the high is that afternoon's, from
                    9am to 7pm. A day's coldest or warmest hour can fall outside those times when a front passes, so they
                    can differ from a midnight-to-midnight low or high. Sources that give day and night forecasts, such as
                    NWS and NewsCenter Maine, show each night's low on the morning it ends.
                </li>
                <li>Coloured cells are well above or below the average low or high for the date. The legend shows the thresholds.</li>
                <li><strong>Consensus</strong> is the average of the sources shown, with the lowest and highest of them beneath. Hiding a source leaves it out, and it needs at least two sources for a date. It isn't coloured.</li>
                <li>Sources with the most days of forecast come first. Use the column list to hide sources, and drag a column heading to move it. These changes reset when you reload the page.</li>
                <li>Blank cells are normal. Sources forecast different numbers of days (HRRR and HRDPS only about 2), NBM and HRRR cover the US only, and NewsCenter Maine covers Maine ZIP codes only.</li>
                <li>A source that can't be reached shows an error in its column, or its last good data if it has any.</li>
                <li>
                    <strong>How the models have done</strong>, below the table, compares each Open-Meteo model's morning lows and afternoon
                    highs over the last week with what the selected station measured, whatever ZIP code is typed. Each number is how many
                    degrees off it was on average, for forecasts made 1 to 3 and 4 to 7 days ahead, and warm or cold says which way it
                    leaned. It loads only when opened. Only Open-Meteo's models are scored, because Open-Meteo keeps its past forecasts and
                    nothing here is stored, and it needs a station with its own readings, so a modelled ZIP has nothing to compare.
                </li>
            </ul>

            <h2>Storm Forecast</h2>
            <p>
                The <RouteLink route="/storm" onNavigate={onNavigate}>Storm Forecast</RouteLink> page compares what each source
                expects for one storm, across several towns, with the alerts for those towns. It was the Snow Forecast page, and
                old links to that still open it.
            </p>
            <ul>
                <li>
                    <strong>Snow</strong>, <strong>Rain</strong>, <strong>Wind</strong> and <strong>Depth</strong> switch what the
                    page shows. Go loads all four at once, so switching uses no more of any source's quota.
                </li>
                <li>
                    <strong>Rain</strong> is all precipitation as water, so it counts melted snow too. Only Open-Meteo forecasts rain on
                    its own; every other source gives water only, so this keeps every row comparable. Its alerts are flood watches and
                    warnings. <strong>Rain in the past week</strong> lists the rain totals reported near each town from 7 days ago through today, whatever dates you chose, newest first, so you can see how wet the ground already is. They aren't this storm's rain, so the Rain table has no Reported row.
                </li>
                <li>
                    <strong>Wind</strong> shows each source's strongest gust on your dates, in mph. Storm timing marks gusts of 30 mph
                    or more, shaded heavier from 46 mph, when the NWS issues a Wind Advisory. Weather Underground's forecast has no gusts,
                    and some Open-Meteo models (AIFS, JMA, WeatherNext) don't give them. Its alerts are wind and tropical storm alerts,
                    and its reports are measured gusts.
                </li>
                <li>
                    <strong>Depth</strong> is snow on the ground now, at its most during your dates and at their end. Only Open-Meteo's
                    models give it, and only some of them. It's worked out by each model from its own snow and melt, never measured.
                    Select a model for its depth hour by hour.
                </li>
                <li>
                    In Snow, a small ratio such as <strong>8:1</strong> beside a total is inches of snow for each inch of water from the
                    same source. About 10:1 is typical; lower is wetter, heavier snow. <strong>mix</strong> marks a source whose water is
                    well beyond what its snow accounts for (under 5:1), so it likely expects rain or sleet as well.
                </li>
                <li>
                    <strong>Spread</strong>, under the averages, gives the lowest and highest source, leaving out partial ones. They
                    <strong> agree</strong> when the gap is within 1 inch of snow, a quarter inch of rain or 10 mph of wind, or a quarter
                    of the average if that's larger, and otherwise <strong>differ</strong>.
                </li>
                <li>
                    <strong>Outage risk</strong> appears above the table for a town when the averages of the sources shown point to heavy
                    wet snow (4 inches or more at 8:1 or wetter), ice of a quarter inch or more, gusts of 40 mph or more with snow or ice,
                    or gusts of 58 mph or more on their own. It's a rough guide, not a forecast from a utility or the NWS.
                </li>
            </ul>
            <p>The rest works the same way in each view:</p>
            <ul>
                <li>Choose the storm's start and end dates (up to 7 days) and press <strong>Go</strong>. Totals cover midnight to midnight on each date. On a phone the dates and towns fold away after Go, leaving a summary and the view switch at the top; <strong>Edit dates and towns</strong> opens them again.</li>
                <li>Notes on how each view's numbers are worked out sit under <strong>About these totals</strong> (or gusts, or snow depth), and the timing and reports sections have their own; select one to read it.</li>
                <li>The towns start as Kittery, Portland, Brunswick, Lewiston, Bethel, Rockland and Bangor. Remove any, or add up to 8 ZIP codes. Your choice is saved in this browser.</li>
                <li>Where a forecast's text gives a range, such as "1 to 3 inches" from NWS or Weather Underground, it fills Low and High. Other sources give one amount, shown in both.</li>
                <li>≥ marks a forecast that doesn't cover all of your dates, so it's a minimum. That happens when a forecast ends first, such as WeatherAPI.com's 3 days, or when it has dropped hours already past, as NWS and Weather Underground do with today. The averages leave these out.</li>
                <li>NewsCenter Maine, WMTW and WGME publish snow totals only as maps, so their rows are for typing in their numbers. Snow, Rain and Wind each keep their own manual rows and values (a gust is one number, in mph). Those values are saved in this browser until you press <strong>Clear manual values</strong>, and count towards the averages. You can rename, add or remove these rows.</li>
                <li>Use the source list to hide rows from the table and the averages. Links below the alerts open each outlet's snow maps.</li>
                <li><strong>Storm timing</strong> shows, for one town at a time, when each source first and last has snow falling on your dates, leaving out flurries. NWS and Weather Underground forecast in 6 to 12-hour blocks, so their times are approximate. Darker shading on a bar means heavier snow, the Agree row counts how many sources have snow falling each hour, a line marks now, and ticks under the dates mark 12am, 6am, 12pm and 6pm. Hover over or tap a bar for the snow in that span and the heaviest hour.</li>
                <li><strong>Hourly</strong>: select a source in Storm timing to see its snow, rain or gusts hour by hour (or block by block for NWS and Weather Underground), its running total beside the other sources, and NWS ice. The charts have a line at each midnight and fainter ones at 6am, 12pm and 6pm. It uses the forecast the page already loaded, so it adds no calls.</li>
                <li>An <strong>ice</strong> row appears under the averages when the National Weather Service expects ice from freezing rain. It's in inches, covers about the next 3 days, and isn't part of the snow averages.</li>
                <li>Once your dates have begun, <strong>Reported</strong> shows the lowest and highest snow totals sent to the National Weather Service from within 10 miles of each town, and <strong>Snow reports</strong> lists them, nearest first. Each place shows its highest report so far, so early reports can be lower than the final total. Reports up to 12 hours after your end date are included, because totals are often sent the next morning. They aren't part of the averages.</li>
                <li>After you press Go, the page's address holds your dates, towns and view, so you can bookmark it or send it to someone. <strong>Copy link to this storm</strong> copies it where the browser allows. Opening a link fills in the dates and towns, and you still press Go. Its towns don't replace your saved ones.</li>
            </ul>

            <h2>Settings</h2>
            <p>
                Open Settings from the gear icon in the top bar, or from the menu on small screens. Choose a colour theme (Auto
                follows your device) and °F or °C. Your choices are saved in this browser.
            </p>
            <p>
                On small touch screens, swipe right on the page to open the menu and left to close it. The radar map, the
                forecast table and other parts you can drag sideways don't open it.
            </p>

            <h2>Android app</h2>
            <p>
                The app works like this site, using your own keys. Its pages are in the bar along the bottom: Station, Daily,
                Maps, Temps (the Temperature Forecast) and Storm. The gear at the top opens Settings, which also has Help,
                the Terms and the Privacy Policy. Setup asks for a ZIP code, then optional Weather Underground,
                Ambient Weather, WeatherAPI.com and AirNow keys, keys for more forecasts (MET Norway, Pirate Weather, Visual Crossing
                and Tomorrow.io), and which stations to include. You can add keys for more than one Ambient
                Weather account, then <strong>Find my stations</strong> lists every station on them to name, give a ZIP code, show or
                hide, and choose as the home station. Anything you skip uses Open-Meteo instead. To change
                them later, open <strong>Data &amp; keys</strong> in Settings.
            </p>
            <p>
                The app's home screen widget shows your default station's temperature, sky, today's high and low and the time
                of the reading, and opens the app when tapped. The <strong>Notifications</strong> section of Settings has three more,
                all for your default station: <strong>Alert notifications</strong> tells you of each new National Weather
                Service alert once, <strong>Temperature in status bar</strong> keeps the temperature in the status bar, and{' '}
                <strong>Morning summary</strong> sends today's forecast and alerts around a time you choose. The widget,
                alerts and status bar check every 15 minutes, or 30 for a Weather Underground station, and use your °F or °C
                setting. If a check fails, they keep their last temperature with the time it was read, and no notification
                is sent.
            </p>
            <p>
                For a Wear OS 5 or later watch there's a Personal Weather watch face, which needs the watch app installed too.
                Turn on <strong>Send weather to watch</strong> in Settings, and choose whether its four columns show the
                next hours or the next days. Above them are the sky, the temperature, and today's high (H) and low (L). It shows your default station, and its colour, clock, arcs and three of its boxes
                can be changed on the watch. The hours keep moving while your phone is out of range, but a reading more
                than 2 hours old isn't shown. Tap the weather on the watch to see when it was read or to refresh it.
            </p>
            <p>
                <strong>Use my location</strong> in setup fills in your ZIP code from your approximate location. In
                the <strong>Backup</strong> section of Settings, <strong>Export settings</strong> saves your stations, names, layouts,
                storm towns, settings and keys to a file in Downloads (Android 10 and later), encrypted with a password
                you choose, and <strong>Import settings</strong> reads one back with that password, on this phone or
                another. On a new phone, choose <strong>Import a settings file</strong> on the first step of setup to skip the rest. The file includes the Watch settings from this app, but not the colour, clock, arcs and boxes you choose on the watch itself, which stay on the watch. The password isn't kept anywhere, so a forgotten one can't be recovered. On Android 12 and later, the Auto theme uses your wallpaper's colours.
            </p>
            <p>
                The <strong>Updates</strong> section of Settings has <strong>Check for updates</strong>, which looks for a
                new version on GitHub, then <strong>Download and install</strong>. Android asks you to allow this the first
                time, and to confirm each install. Your settings and keys stay. <strong>Notify me about new versions</strong>,
                off at first, checks once a day and tells you of each new version once. A copy of the app that wasn't
                installed from GitHub can't be updated this way, and the watch app and watch face are updated separately.
            </p>
            <p>
                In the app, pull down from the top of the Station, Daily Forecast and Alerts pages to load them again. Readings
                come fresh after a minute, while forecasts keep the copy the app already has for up to an hour.
            </p>

            <h2>Data sources</h2>
            <ul>
                <li>Station readings: Ambient Weather and <a href="https://www.wunderground.com/">Weather Underground</a>, with modelled estimates from <a href="https://open-meteo.com/">Open-Meteo</a></li>
                <li>Forecasts: <a href="https://open-meteo.com/">Open-Meteo</a> (ECMWF, ECMWF AIFS, GFS, NBM, HRRR, GEM, HRDPS, ICON, UKMO, JMA, Météo-France, CMA and WeatherNext models, <a href="https://creativecommons.org/licenses/by/4.0/">CC BY 4.0</a>), <a href="https://www.weather.gov/">National Weather Service</a>, Weather Underground, <a href="https://www.met.no/en">MET Norway</a> (<a href="https://creativecommons.org/licenses/by/4.0/">CC BY 4.0</a>), <a href="https://pirateweather.net/">Pirate Weather</a>, <a href="https://www.visualcrossing.com/">Visual Crossing Weather</a>, <a href="https://www.tomorrow.io/">Tomorrow.io</a> and <a href="https://www.newscentermaine.com/">NewsCenter Maine</a></li>
                <li>Snow forecasts: <a href="https://www.weather.gov/">National Weather Service</a>, Weather Underground, <a href="https://www.weatherapi.com/" title="Free Weather API">WeatherAPI.com</a>, Pirate Weather, Visual Crossing, Tomorrow.io and Open-Meteo, with rain from MET Norway</li>
                <li>Snow reports: National Weather Service Local Storm Reports, from the <a href="https://mesonet.agron.iastate.edu/">Iowa Environmental Mesonet</a></li>
                <li>Alerts, radar and the weather map: <a href="https://www.weather.gov/">National Weather Service</a> and NOAA, including <a href="https://nowcoast.noaa.gov/">nowCOAST</a> satellite and lightning</li>
                <li>Averages, records and climate station measurements: <a href="https://www.rcc-acis.org/">ACIS</a></li>
                <li>Sun and moon data: Open-Meteo and the <a href="https://aa.usno.navy.mil/">US Naval Observatory</a></li>
                <li>Tide predictions: <a href="https://tidesandcurrents.noaa.gov/">NOAA Tides and Currents</a></li>
                <li>River levels and forecasts: the <a href="https://water.noaa.gov/">National Water Prediction Service</a></li>
                <li>Aurora outlook: NOAA's <a href="https://www.swpc.noaa.gov/">Space Weather Prediction Center</a></li>
                <li>Outdoor air quality: <a href="https://www.airnow.gov/">AirNow</a> and Open-Meteo, from Copernicus CAMS</li>
                <li>Rain in the next hour: Open-Meteo</li>
                <li>ZIP code locations: <a href="https://www.zippopotam.us/">Zippopotam.us</a></li>
                <li>Map: <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors</li>
            </ul>

            <p>
                See also the <RouteLink route="/terms" onNavigate={onNavigate}>Terms of Use</RouteLink> and <RouteLink route="/privacy" onNavigate={onNavigate}>Privacy Policy</RouteLink>.
            </p>
        </main>
    );
}

export default HelpPage;
