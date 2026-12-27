import RouteLink from '../components/RouteLink';
import type { Route } from '../useRoute';

interface PrivacyPageProps {
    onNavigate: (route: Route) => void;
}

function PrivacyPage({ onNavigate }: PrivacyPageProps) {
    return (
        <main className="prose">
            <header>
                <h1>Privacy Policy</h1>
                <p className="location">Effective December 27, 2026</p>
            </header>

            <p>
                This site collects almost nothing. It has no accounts, cookies, analytics or advertising, and no database of
                visitors. "We" means the site operator.
            </p>

            <h2>What stays in your browser</h2>
            <p>Your preferences are saved in your browser's local storage. They aren't sent to us or shared between devices.</p>
            <ul>
                <li>Colour theme</li>
                <li>Temperature unit</li>
                <li>Default station</li>
                <li>The order of the Station page's cards and charts, and which ones you've collapsed</li>
                <li>Stations you've added (up to 20), with the ZIP code you found each one by</li>
                <li>Names you've given stations in this browser</li>
                <li>The Storm Forecast page's towns, and the snow, rain and gust amounts you type into its manual rows</li>
            </ul>
            <p>To remove them, clear this site's data in your browser settings.</p>

            <h2>What reaches the server</h2>
            <p>
                When you enter a ZIP code or station ID, or select a station, the site's server uses it to fetch weather data.
                Results are held in memory for a short time, then discarded, and aren't saved to disk. The site doesn't link
                them to you or keep a record of your visits. If a data request fails, a short warning that can include the ZIP
                code or station ID is written to the server's log. The network and hosting equipment that runs the site may keep
                their own routine connection records.
            </p>

            <h2>Data sources the server contacts</h2>
            <p>
                The server requests data on your behalf, sending a ZIP code, station ID or coordinates. Your IP address isn't
                passed on to these services. To limit station lookups, the server keeps your IP address in memory with a count
                of your lookups and the Weather Underground stations you've opened for up to an hour. It isn't logged or saved.
            </p>
            <ul>
                <li>Open-Meteo: forecasts, past forecasts for comparing models with a station, rain in the next hour, modelled air quality, modelled conditions for a ZIP code or a station's location, and past sunrise and sunset times</li>
                <li>National Weather Service: forecasts and alerts</li>
                <li>Weather Underground: forecasts for a ZIP code or a station's location, station readings and station search</li>
                <li>Ambient Weather: readings from the stations on the configured accounts</li>
                <li>ACIS: averages, records and climate station measurements</li>
                <li>US Naval Observatory: sun and moon data</li>
                <li>NOAA Tides and Currents: tide predictions. It's sent a tide station ID and dates, not a ZIP code; the nearest station is picked on the server from NOAA's list</li>
                <li>AirNow: measured outdoor air quality near a station's location, only when an AirNow key is set</li>
                <li>National Water Prediction Service: river gauges near a station's location, their levels and forecasts</li>
                <li>NOAA Space Weather Prediction Center: the aurora forecast. It's sent nothing about you or your location; the same files serve every station</li>
                <li>Zippopotam.us: ZIP code locations</li>
                <li>NewsCenter Maine: Maine forecasts</li>
                <li>WeatherAPI.com: snow, rain and wind forecasts</li>
                <li>MET Norway: forecasts, only when an app name and contact is set. It's sent the location and that name and contact</li>
                <li>Pirate Weather and Tomorrow.io: forecasts, only when their keys are set</li>
                <li>Visual Crossing: forecasts, with or without a key</li>
                <li>Iowa Environmental Mesonet: snow and rain totals and wind gusts reported to the National Weather Service. It's sent a state and dates, not a ZIP code</li>
            </ul>

            <h2>Services your browser contacts directly</h2>
            <p>
                The Maps page loads map images, weather station wind reports and weather warnings directly
                from <a href="https://www.noaa.gov/">NOAA</a> (its radar, nowCOAST and National Weather Service map services) and map tiles
                from <a href="https://www.openstreetmap.org/">OpenStreetMap</a>. Like any website, those services can see your IP
                address, and which map areas you view. Their own privacy policies apply. Other pages don't contact them.
            </p>

            <h2>The Android app</h2>
            <p>
                The Android app has no server. It runs on your phone and contacts the data sources above directly, so they can
                see your IP address, and it uses any Weather Underground, Ambient Weather, WeatherAPI.com, AirNow, Pirate Weather, Visual Crossing and Tomorrow.io
                keys you enter, and the app name and contact you give MET Norway. It also calls NOAA
                and OpenStreetMap for the Maps page, as a browser does.
            </p>
            <ul>
                <li>Your keys are encrypted with Android's secure storage, and aren't sent to us or included in Android backups.</li>
                <li>Your ZIP code, chosen stations, and the names, ZIP codes and home choice you give Ambient Weather stations are saved on your phone, along with the preferences listed above.</li>
                <li>
                    While a home screen widget is placed, or alert notifications, the status bar temperature or sending to a watch are on, the app
                    checks your default station in the background every 15 minutes, or 30 for a Weather Underground station.
                    The morning summary checks it once a day. The app keeps only what the widget shows (the temperature, sky,
                    today's high and low and when it was read), the IDs of alerts it has already shown, so each notifies once,
                    and these settings, including your summary time.
                </li>
                <li>
                    <strong>Send weather to watch</strong>, off at first, sends your default station's name, latest reading and
                    short forecast to the Personal Weather app on your Wear OS watch, which keeps only the latest of each. The
                    name can be the station's town or neighbourhood, and the forecast includes your time zone. Your keys,
                    ZIP code and coordinates aren't sent. It goes through Google Play services, as all watch data does, and
                    Google may relay it over the internet when the watch isn't near your phone. Turning it off removes it from
                    the watch. Steps, heart rate, calendar events and notifications on the watch face are shown by the watch
                    itself, and the app never receives them.
                </li>
                <li>
                    <strong>Use my location</strong> in setup asks Android for your approximate location once. Android's
                    geocoder, which may send it to Google, turns it into a ZIP code. Only the ZIP code is kept.
                </li>
                <li>
                    <strong>Export settings</strong> writes your choices and keys to a file in your Downloads folder,
                    encrypted with a password you choose (AES-256). The password isn't stored, on the phone or anywhere else,
                    and without it the file can't be read.
                    The file stays on your phone unless you share it. <strong>Import settings</strong> only reads the file you pick.
                </li>
                <li>
                    <strong>Check for updates</strong> asks GitHub for the app's latest version, and <strong>Download and
                    install</strong> downloads it from there, so GitHub can see your IP address. <strong>Notify me about new
                    versions</strong>, off at first, makes the same check once a day in the background. Nothing about you, your
                    stations or your keys is sent. The app keeps this setting, the last version it told you about, and the
                    downloaded file until it's installed. <a href="https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement">GitHub's
                    privacy statement</a> applies.
                </li>
                <li>Uninstalling the app removes all of this, apart from any settings file you exported. You can also remove your keys from Data &amp; keys in Settings.</li>
            </ul>

            <h2>Changes</h2>
            <p>
                We may update this policy, and the date above shows when it last changed. It works alongside
                the <RouteLink route="/terms" onNavigate={onNavigate}>Terms of Use</RouteLink>.
            </p>
        </main>
    );
}

export default PrivacyPage;
