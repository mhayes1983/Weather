import { useEffect, useRef, useState, type CSSProperties, type Dispatch, type SetStateAction } from 'react';
import L from 'leaflet';
import 'leaflet/dist/leaflet.css';
import {
    arcgisImageTileUrl, arcgisTileUrl, fetchRadarTimes, fetchSwatches, fetchTemperatureLegend, hasActiveTropicalStorm, legendUrl,
    mapModes, type LegendKeyEntry, type LegendScale, type MapMode, type MapModeId, type Swatch, type TemperatureLegendStep,
} from '../api/radar';
import { fetchHazards, hazardColour, hazardsAt, hazardsInView, type Hazard, type HazardLine } from '../api/hazards';
import { imageVersion, keepLayer, mapLayerKey, selectFrames } from '../api/radarFrames';
import {
    describeWind, fetchWindReports, windBand, windBands, windLayerForZoom, windReportKey, type WindReport,
} from '../api/windReports';
import { shadeWind, windShadeColour, windShadeGradient, windShadeMaxMph } from '../api/windShade';
import { displayTemperature, type Unit } from '../temperature';

const frameMs = 700;
const lastFrameMs = 1_500;
// Matches the key's swatches in App.css.
const overlayOpacity = 0.55;
const windShadeOpacity = 0.5;

function toArea(bounds: L.LatLngBounds) {
    return { west: bounds.getWest(), south: bounds.getSouth(), east: bounds.getEast(), north: bounds.getNorth() };
}

const areas: { label: string; bounds: L.LatLngBoundsLiteral }[] = [
    { label: 'Maine', bounds: [[42.9, -71.2], [47.5, -66.8]] },
    { label: 'Northeast', bounds: [[38.5, -80.5], [47.6, -66.8]] },
];

function formatFrame(time: string) {
    return new Date(time).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' });
}

function frameKey(mode: MapMode, time: string) {
    return mapLayerKey(mode.id, time);
}

function overlayKey(mode: MapMode) {
    return `${mode.id}|overlay`;
}

// A static image's URL carries its version, so a newer image gets a new URL and
// browsers don't show a cached one.
function createLayer(mode: MapMode, time: string | undefined, version: number): L.TileLayer {
    if (mode.kind === 'arcgis') {
        const layer = L.tileLayer('', { opacity: 0, attribution: mode.attribution, zIndex: 2 });
        layer.getTileUrl = coords =>
            arcgisTileUrl(mode.service, mode.layer, coords.x, coords.y, coords.z, version);
        return layer;
    }

    if (mode.kind === 'arcgisImage') {
        const layer = L.tileLayer('', { opacity: 0, attribution: mode.attribution, zIndex: 2 });
        layer.getTileUrl = coords => arcgisImageTileUrl(mode, coords.x, coords.y, coords.z, version);
        return layer;
    }

    return L.tileLayer.wms(mode.service, {
        layers: mode.layer,
        format: 'image/png',
        transparent: true,
        version: '1.3.0',
        opacity: 0,
        zIndex: 2,
        attribution: mode.attribution,
        ...(time ? { time } : {}),
    });
}

// A station's wind as an arrow pointing the way it blows, coloured by its sustained
// speed, with the speed and any gust beside it. A calm or variable wind has a dot, and
// a calm one no label. A focusable marker can be reached with Tab, which opens its
// tooltip; zoomed out there are too many to tab through.
function windMarker(report: WindReport, focusable: boolean) {
    const speed = Math.round(report.mph);
    const element = document.createElement('div');
    element.className = 'wind-station';
    element.style.setProperty('--wind-colour', windBand(report.mph).colour);

    const arrow = report.direction === undefined || speed === 0
        ? '<circle r="4" />'
        : `<path d="M0,-9 L5.5,5 L0,2 L-5.5,5 Z" transform="rotate(${(report.direction + 180) % 360})" />`;
    element.innerHTML = `<svg viewBox="-10 -10 20 20" aria-hidden="true">${arrow}</svg>`;

    // A dot alone is calm, which leaves room for the stations with wind.
    if (speed > 0 || report.gustMph !== undefined) {
        const label = document.createElement('span');
        label.textContent = `${speed}${report.gustMph === undefined ? '' : ` G${Math.round(report.gustMph)}`}`;
        element.append(label);
    }

    // Built as text, because station names come from another service.
    const description = describeWind(report);
    const tooltip = document.createElement('span');
    tooltip.textContent = description;

    const marker = L.marker([report.lat, report.lon], {
        icon: L.divIcon({ html: element, className: 'wind-marker', iconSize: [24, 24], iconAnchor: [12, 12] }),
        keyboard: focusable,
    }).bindTooltip(tooltip, { direction: 'top', offset: [0, -10] });

    // Leaflet makes a focusable marker a button, which needs a name.
    if (focusable) {
        marker.on('add', () => marker.getElement()?.setAttribute('aria-label', description));
    }

    return marker;
}

// The colour between stations, as a canvas stretched over the area it covers, so it moves and zooms with the map. The
// grid is even in the map's own projection, which is what lets a plain image line up. It lies above the map and
// under the markers.
function windShading(reports: WindReport[], area: L.LatLngBounds, zoom: number) {
    const shade = shadeWind(reports, toArea(area), zoom);
    const canvas = document.createElement('canvas');
    canvas.width = shade.width;
    canvas.height = shade.height;

    const context = canvas.getContext('2d');
    if (context) {
        const image = context.createImageData(shade.width, shade.height);
        shade.solidity.forEach((solidity, cell) => {
            if (solidity > 0) {
                image.data.set([...windShadeColour(shade.mph[cell]), solidity * 255], cell * 4);
            }
        });
        context.putImageData(image, 0, 0);
    }

    // Leaflet's SVG overlay places any element it's given. Unlike an image, a canvas draws at once, so a refresh
    // doesn't flash.
    const bounds: L.LatLngBoundsLiteral = [[shade.area.south, shade.area.west], [shade.area.north, shade.area.east]];
    return L.svgOverlay(canvas as unknown as SVGElement, bounds, { opacity: windShadeOpacity });
}

// What covers a point, for the label beside the pointer and the pop-up on a tap. Built as text, because the names come
// from another service.
function hazardList(lines: HazardLine[]) {
    const list = document.createElement('ul');
    list.className = 'hazard-list';
    for (const { name, colour, when } of lines) {
        const item = document.createElement('li');
        const swatch = document.createElement('span');
        swatch.className = 'hazard-swatch';
        swatch.style.setProperty('--hazard-colour', colour);
        const title = document.createElement('strong');
        title.textContent = name;
        const text = document.createElement('span');
        text.append(title, when ? ` ${when}` : '');
        item.append(swatch, text);
        list.append(item);
    }

    return list;
}

// The kinds of warning in view, or why they aren't known.
interface HazardKey {
    names?: string[];
    failed: boolean;
    complete: boolean;
}

const noHazardKey: HazardKey = { failed: false, complete: true };

type FailedTile = { key: string; tile: HTMLElement };

function trackTiles(layer: L.TileLayer, layerKey: string, setFailedTiles: Dispatch<SetStateAction<FailedTile[]>>) {
    layer.on('tileerror', ({ tile }) => setFailedTiles(failed => [...failed, { key: layerKey, tile }]));
    layer.on('tileunload', ({ tile }) => setFailedTiles(failed =>
        failed.some(other => other.tile === tile) ? failed.filter(other => other.tile !== tile) : failed));
}

interface RadarPageProps {
    unit: Unit;
}

function RadarPage({ unit }: RadarPageProps) {
    const mapElement = useRef<HTMLDivElement>(null);
    const map = useRef<L.Map>(null);
    const layers = useRef(new Map<string, L.TileLayer>());

    const [modeId, setModeId] = useState<MapModeId>('radar');
    const [frames, setFrames] = useState<string[]>([]);
    const [selected, setSelected] = useState<string>();
    const [shown, setShown] = useState<string>();
    const [playing, setPlaying] = useState(false);
    // On phones the map types are a list opened from a button on the map.
    const [pickerOpen, setPickerOpen] = useState(false);
    const [timesFailed, setTimesFailed] = useState(false);
    const [failedTiles, setFailedTiles] = useState<FailedTile[]>([]);
    const [staticVersion, setStaticVersion] = useState(0);
    const [windFailed, setWindFailed] = useState(false);
    const [windIncomplete, setWindIncomplete] = useState(false);
    // Whether the shown map is still fetching images (after a pan or zoom, say) or reports.
    const [tilesLoading, setTilesLoading] = useState(false);
    const [windLoading, setWindLoading] = useState(false);
    const [hazardKey, setHazardKey] = useState(noHazardKey);
    const windGroup = useRef<L.LayerGroup>(null);
    // Modes offered only while active, such as hurricanes, once a check has found them.
    const [activeModes, setActiveModes] = useState<MapModeId[]>([]);
    const [tropicalChecked, setTropicalChecked] = useState(false);

    const mode = mapModes.find(candidate => candidate.id === modeId)!;

    // The newest frame shows unless the user or the loop has picked another.
    const newest = frames.at(-1);
    const current = selected && frames.includes(selected) ? selected : newest;
    const key = mapLayerKey(mode.id, current, mode.animated ? undefined : staticVersion);
    const tilesFailed = failedTiles.some(failed => failed.key === shown || failed.key === overlayKey(mode));
    // Until the chosen map's images have loaded, the previous one stays up, so this says so.
    const loading = mode.kind === 'stations' ? windLoading : shown !== key || tilesLoading;

    // Hurricanes are offered only while NHC has a cone: one small call when the page opens,
    // then again on the mode's refresh interval while the page is visible, so a storm that
    // forms or ends while it's open is noticed.
    useEffect(() => {
        const controller = new AbortController();
        const interval = mapModes.find(candidate => candidate.id === 'tropical')!.refreshMs;
        let checkedAt = 0;

        function check() {
            if (document.hidden || Date.now() - checkedAt < interval - 1000) {
                return;
            }

            checkedAt = Date.now();
            hasActiveTropicalStorm(controller.signal)
                .then(active => {
                    setActiveModes(active ? ['tropical'] : []);
                    setTropicalChecked(true);
                })
                .catch(() => {
                    // A failed check changes nothing: the mode stays as the last check left it.
                });
        }

        check();
        const timer = window.setInterval(check, interval);
        document.addEventListener('visibilitychange', check);

        return () => {
            controller.abort();
            window.clearInterval(timer);
            document.removeEventListener('visibilitychange', check);
        };
    }, []);

    // The open mode stays offered even once it's no longer active, so its button doesn't vanish.
    const offered = mapModes.filter(candidate =>
        !candidate.onlyWhenActive || activeModes.includes(candidate.id) || candidate.id === modeId);
    const inactive = Boolean(mode.onlyWhenActive) && tropicalChecked && !activeModes.includes(mode.id);

    useEffect(() => {
        const loadedLayers = layers.current;
        const radarMap = L.map(mapElement.current!, { minZoom: 4, maxZoom: 10 });
        radarMap.fitBounds(areas[0].bounds);

        L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
            attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors',
        }).addTo(radarMap);

        map.current = radarMap;

        return () => {
            radarMap.remove();
            map.current = null;
            loadedLayers.clear();
        };
    }, []);

    useEffect(() => {
        const controller = new AbortController();

        // Asks for the newest scan again when the times can't be loaded. Browsers reuse
        // images with an unchanged URL, so this asks for the current time, which NOAA
        // answers with its nearest scan.
        function refreshLatest() {
            const layer = layers.current.get(mapLayerKey(mode.id, undefined));
            if (layer instanceof L.TileLayer.WMS) {
                const latest = { layers: mode.layer, time: new Date().toISOString() };
                layer.setParams(latest);
            }
        }

        function load() {
            // A static image moves to a new version, and so a new layer, only once its
            // refresh interval has passed. The old one stays up until the new one loads.
            if (!mode.animated) {
                setStaticVersion(imageVersion(mode.refreshMs));
                return;
            }

            fetchRadarTimes(mode, controller.signal)
                .then(times => {
                    setFrames(selectFrames(times));
                    setTimesFailed(false);
                })
                .catch(() => {
                    if (!controller.signal.aborted) {
                        setTimesFailed(true);
                        refreshLatest();
                    }
                });
        }

        function loadIfVisible() {
            if (!document.hidden) {
                load();
            }
        }

        if (mode.animated) {
            load();
        }
        const timer = window.setInterval(loadIfVisible, mode.refreshMs);
        document.addEventListener('visibilitychange', loadIfVisible);

        return () => {
            controller.abort();
            window.clearInterval(timer);
            document.removeEventListener('visibilitychange', loadIfVisible);
        };
    }, [mode]);

    // A mode's overlay sits under its main layer at the newest time.
    useEffect(() => {
        const overlay = mode.overlay;
        if (!overlay) {
            return;
        }

        const radarMap = map.current!;

        // The version changes the tiles' addresses, so a refresh skips the browser's cached ones.
        function createOverlay() {
            const created = L.tileLayer('', { opacity: overlayOpacity, zIndex: 1, attribution: overlay!.attribution });
            const version = Date.now();
            created.getTileUrl = coords => arcgisTileUrl(overlay!.service, overlay!.layer, coords.x, coords.y, coords.z, version);
            trackTiles(created, overlayKey(mode), setFailedTiles);
            return created.addTo(radarMap);
        }

        let shownLayer = createOverlay();
        let pending: L.TileLayer | undefined;
        let loadedAt = Date.now();

        // Like the temperature layer, a newer overlay loads as a new layer and replaces the old one once
        // it's ready. setParams would clear every tile first, blanking the warnings on each refocus.
        // Coming back to the tab only refreshes when the interval has passed.
        function refresh() {
            if (document.hidden || pending || Date.now() - loadedAt < mode.refreshMs - 1000) {
                return;
            }

            const next = createOverlay();
            pending = next;
            loadedAt = Date.now();
            next.once('load', () => {
                shownLayer.remove();
                shownLayer = next;
                pending = undefined;
            });
        }

        const timer = window.setInterval(refresh, mode.refreshMs);
        document.addEventListener('visibilitychange', refresh);

        return () => {
            window.clearInterval(timer);
            document.removeEventListener('visibilitychange', refresh);
            shownLayer.remove();
            pending?.remove();
        };
    }, [mode]);

    // The warnings' names and outlines, for the area around the view, so a shaded area can be named without a request
    // each time the pointer moves, and the key lists only what's in view.
    useEffect(() => {
        if (mode.legend !== 'hazards') {
            return;
        }

        const radarMap = map.current!;
        const controller = new AbortController();
        let loaded: { zoom: number; area: L.LatLngBounds; hazards: Hazard[]; complete: boolean } | undefined;
        let pending: { zoom: number; area: L.LatLngBounds } | undefined;
        let loadedAt = 0;

        function covers(candidate: { zoom: number; area: L.LatLngBounds } | undefined) {
            return candidate !== undefined && candidate.zoom === radarMap.getZoom() && candidate.area.contains(radarMap.getBounds());
        }

        function showKey() {
            if (loaded) {
                setHazardKey({ names: hazardsInView(loaded.hazards, toArea(radarMap.getBounds())), failed: false, complete: loaded.complete });
            }
        }

        function load() {
            const request = { zoom: radarMap.getZoom(), area: radarMap.getBounds().pad(0.3) };
            pending = request;
            fetchHazards(toArea(request.area), request.zoom, controller.signal)
                .then(({ hazards, complete }) => {
                    if (pending === request) {
                        pending = undefined;
                        loaded = { ...request, hazards, complete };
                        loadedAt = Date.now();
                        showKey();
                    }
                })
                .catch(() => {
                    // Old names could be wrong, so a failure drops them and says so.
                    if (pending === request && !controller.signal.aborted) {
                        pending = undefined;
                        loaded = undefined;
                        tooltip.remove();
                        setHazardKey({ failed: true, complete: true });
                    }
                });
        }

        function handleMove() {
            if (covers(loaded)) {
                pending = undefined;
                showKey();
            } else if (!covers(pending)) {
                load();
            }
        }

        function refresh() {
            if (!document.hidden && !pending && Date.now() - loadedAt >= mode.refreshMs - 1000) {
                load();
            }
        }

        const tooltip = L.tooltip({ className: 'hazard-tooltip', direction: 'top', offset: [0, -8] });

        function linesAt(point: L.LatLng) {
            return loaded ? hazardsAt(loaded.hazards, point.lat, point.lng, Date.now()) : [];
        }

        function handlePointer({ latlng }: L.LeafletMouseEvent) {
            const lines = linesAt(latlng);
            if (lines.length > 0) {
                tooltip.setLatLng(latlng).setContent(hazardList(lines)).addTo(radarMap);
            } else {
                tooltip.remove();
            }
        }

        function hideTooltip() {
            tooltip.remove();
        }

        function handleClick({ latlng }: L.LeafletMouseEvent) {
            const lines = linesAt(latlng);
            tooltip.remove();
            if (lines.length > 0) {
                L.popup({ className: 'hazard-popup', maxWidth: 260 }).setLatLng(latlng).setContent(hazardList(lines)).openOn(radarMap);
            }
        }

        load();
        const timer = window.setInterval(refresh, mode.refreshMs);
        document.addEventListener('visibilitychange', refresh);
        radarMap.on('moveend', handleMove);
        radarMap.on('click', handleClick);

        // A tap also reports the pointer moving, which would put the label over the pop-up.
        const canHover = window.matchMedia('(hover: hover)').matches;
        if (canHover) {
            radarMap.on('mousemove', handlePointer);
            radarMap.on('mouseout movestart', hideTooltip);
        }

        return () => {
            controller.abort();
            window.clearInterval(timer);
            document.removeEventListener('visibilitychange', refresh);
            radarMap.off('moveend', handleMove);
            radarMap.off('click', handleClick);
            radarMap.off('mousemove', handlePointer);
            radarMap.off('mouseout movestart', hideTooltip);
            tooltip.remove();
            radarMap.closePopup();
        };
    }, [mode]);

    // Station reports are drawn as markers, for the stations in view, from NOAA's pick of
    // stations for the zoom level. A refresh keeps the old markers until new reports load.
    useEffect(() => {
        const radarMap = map.current!;
        if (mode.kind !== 'stations') {
            windGroup.current?.remove();
            windGroup.current = null;
            return;
        }

        const group = windGroup.current ?? L.layerGroup().addTo(radarMap);
        windGroup.current = group;
        radarMap.attributionControl.addAttribution(mode.attribution);

        const controller = new AbortController();
        let loaded: { layer: number; area: L.LatLngBounds; reports: WindReport[] } | undefined;
        let pending: { layer: number; area: L.LatLngBounds } | undefined;
        // The markers drawn from `drawnFrom`, by station, so a pan only adds and removes
        // the stations crossing the edge of the view.
        let drawnFrom: typeof loaded;
        const markers = new Map<string, L.Marker>();

        // Asks for a margin around the view, so small moves need no new request.
        function load(layer: number, view: L.LatLngBounds) {
            if (pending && pending.layer === layer && pending.area.contains(view)) {
                return;
            }

            const area = view.pad(0.5);
            const request = { layer, area };
            pending = request;
            setWindLoading(true);
            fetchWindReports(layer, toArea(area), controller.signal)
                .then(({ reports, complete }) => {
                    if (pending !== request) {
                        return;
                    }

                    pending = undefined;
                    setWindLoading(false);
                    loaded = { layer, area, reports };
                    setWindFailed(false);
                    setWindIncomplete(!complete);
                    draw();
                })
                .catch(() => {
                    if (pending === request) {
                        pending = undefined;
                        setWindLoading(false);
                    }
                    if (!controller.signal.aborted) {
                        setWindFailed(true);
                    }
                });
        }

        function draw() {
            const layer = windLayerForZoom(radarMap.getZoom());
            const view = radarMap.getBounds();
            if (!loaded || loaded.layer !== layer || !loaded.area.contains(view)) {
                load(layer, view);
                return;
            }

            if (drawnFrom !== loaded) {
                group.clearLayers();
                markers.clear();
                drawnFrom = loaded;
                group.addLayer(windShading(loaded.reports, loaded.area, radarMap.getZoom()));
            }

            // Every station is reachable by keyboard only at full detail, where few are in view.
            const focusable = layer === windLayerForZoom(Infinity);
            const shown = view.pad(0.2);
            const wanted = new Set<string>();
            for (const report of loaded.reports) {
                if (!shown.contains([report.lat, report.lon])) {
                    continue;
                }

                const key = windReportKey(report);
                wanted.add(key);
                if (!markers.has(key)) {
                    const marker = windMarker(report, focusable);
                    markers.set(key, marker);
                    group.addLayer(marker);
                }
            }

            for (const [key, marker] of markers) {
                if (!wanted.has(key)) {
                    group.removeLayer(marker);
                    markers.delete(key);
                }
            }
        }

        draw();
        radarMap.on('moveend', draw);

        return () => {
            controller.abort();
            radarMap.off('moveend', draw);
            radarMap.attributionControl.removeAttribution(mode.attribution);
        };
    }, [mode, staticVersion]);

    useEffect(() => {
        const radarMap = map.current!;
        const loadedLayers = layers.current;
        const frameKeys = frames.map(frame => frameKey(mode, frame));

        // Station modes draw markers instead of images.
        if (mode.kind === 'stations') {
            loadedLayers.forEach(layer => layer.remove());
            loadedLayers.clear();
            return;
        }

        let layer = loadedLayers.get(key);
        if (!layer) {
            layer = createLayer(mode, current, staticVersion);
            trackTiles(layer, key, setFailedTiles);
            layer.addTo(radarMap);
            loadedLayers.set(key, layer);
        }

        const target = layer;

        // The old frame, even from another mode, stays up until the new one has loaded,
        // so the map doesn't flash.
        function reveal() {
            loadedLayers.forEach((other, otherKey) => {
                const keep = keepLayer(otherKey, key, playing, frameKeys);
                if (!keep) {
                    other.remove();
                    loadedLayers.delete(otherKey);
                } else {
                    other.setOpacity(other === target ? mode.opacity : 0);
                }
            });
            setShown(key);
        }

        // Pans and zooms load more tiles into the layer already shown.
        const startLoading = () => setTilesLoading(true);
        const stopLoading = () => setTilesLoading(false);
        target.on('loading', startLoading);
        target.on('load', stopLoading);
        setTilesLoading(target.isLoading());

        if (target.isLoading()) {
            target.once('load', reveal);
        } else {
            queueMicrotask(reveal);
        }

        return () => {
            target.off('load', reveal);
            target.off('loading', startLoading);
            target.off('load', stopLoading);
        };
    }, [mode, key, current, frames, playing, staticVersion]);

    useEffect(() => {
        if (!playing || frames.length < 2 || shown !== key || !current) {
            return;
        }

        const index = frames.indexOf(current);
        const timer = window.setTimeout(
            () => setSelected(frames[(index + 1) % frames.length]),
            index === frames.length - 1 ? lastFrameMs : frameMs);

        return () => window.clearTimeout(timer);
    }, [playing, frames, shown, key, current]);

    function handleMode(next: MapModeId) {
        if (next === modeId) {
            return;
        }

        const nextMode = mapModes.find(candidate => candidate.id === next)!;
        if (!nextMode.animated) {
            setStaticVersion(imageVersion(nextMode.refreshMs));
        }

        setPickerOpen(false);
        setModeId(next);
        setFrames([]);
        setSelected(undefined);
        setPlaying(false);
        setTimesFailed(false);
        setWindFailed(false);
        setWindIncomplete(false);
        setHazardKey(noHazardKey);
    }

    function handleSlider(index: number) {
        setPlaying(false);
        setSelected(frames[index]);
    }

    function handleShowLatest() {
        setPlaying(false);
        setSelected(undefined);
    }

    function timeLabel() {
        if (!mode.animated) {
            return mode.latestLabel ?? 'Latest image';
        }

        if (!current) {
            return 'Latest image';
        }

        return `${formatFrame(current)}${current === newest && !timesFailed ? ' (latest)' : ''}`;
    }

    // Phones show these on the map and wide screens above and below it. CSS hides one copy of each, which also
    // takes it out of the accessibility tree, so each is only met once.
    const modeGroups =
        <div className="radar-mode-groups">
            {([['now', 'Now'], ['outlook', 'Outlooks']] as const).map(([group, title]) =>
                <div key={group} className="radar-buttons radar-modes" role="group" aria-label={`${title} maps`}>
                    <span className="radar-mode-title" aria-hidden="true">{title}</span>
                    {offered.filter(candidate => candidate.group === group).map(candidate =>
                        <button
                            key={candidate.id}
                            type="button"
                            aria-pressed={candidate.id === modeId}
                            onClick={() => handleMode(candidate.id)}>
                            {candidate.label}
                        </button>
                    )}
                </div>
            )}
        </div>;

    const areaButtons =
        <div className="radar-buttons" role="group" aria-label="Map area">
            {areas.map(area =>
                <button key={area.label} type="button" onClick={() => map.current?.fitBounds(area.bounds)}>
                    {area.label}
                </button>
            )}
        </div>;

    const playButtons = frames.length > 1 &&
        <div className="radar-buttons">
            <button type="button" onClick={() => setPlaying(!playing)}>{playing ? 'Pause' : 'Play'}</button>
            <button type="button" disabled={current === newest} onClick={handleShowLatest}>Latest</button>
        </div>;

    const slider = frames.length > 1 && current &&
        <label className="radar-slider">
            <span>{formatFrame(frames[0])}</span>
            <input
                type="range"
                aria-label="Map time"
                aria-valuetext={formatFrame(current)}
                min={0}
                max={frames.length - 1}
                value={frames.indexOf(current)}
                onChange={event => handleSlider(Number(event.target.value))}
            />
            <span>{formatFrame(frames[frames.length - 1])}</span>
        </label>;

    return (
        <main className="radar-page">
            <header className="radar-header">
                <h1>Weather Map</h1>
                <p className="location">{mode.label} · {timeLabel()}</p>
            </header>

            <div className="radar-wide">
                {modeGroups}
                <div className="controls">
                    {areaButtons}
                    {playButtons}
                </div>
            </div>

            {timesFailed &&
                <p className="error" role="alert">
                    {newest
                        ? `Map times couldn't be refreshed, so the newest image here is from ${formatFrame(newest)}.`
                        : 'The loop is unavailable, so only the latest image is shown.'}
                </p>}
            {tilesFailed && <p className="error" role="alert">Some map images couldn't be loaded.</p>}
            {inactive &&
                <p role="status">There's no active tropical storm or hurricane now, so this map is empty.</p>}
            {windFailed && mode.kind === 'stations' &&
                <p className="error" role="alert">Wind reports couldn't be loaded, so the map may be empty or out of date.</p>}
            {windIncomplete && !windFailed && mode.kind === 'stations' &&
                <p className="error" role="status">There are too many stations around this view to show them all, so some are missing. Zoom in to see every station.</p>}

            <div className="radar-map-frame">
                <div ref={mapElement} className="radar-map" role="application" aria-label={`Zoomable ${mode.label.toLowerCase()} map`} />
                <div className="radar-narrow radar-overlay-top">
                    <button
                        type="button"
                        className="radar-mode-toggle"
                        aria-expanded={pickerOpen}
                        aria-controls="radar-mode-picker"
                        onClick={() => setPickerOpen(!pickerOpen)}
                        onKeyDown={event => event.key === 'Escape' && setPickerOpen(false)}
                    >
                        {mode.label} <span aria-hidden="true">{pickerOpen ? '▴' : '▾'}</span>
                    </button>
                    <span className="radar-overlay-time">{timeLabel()}</span>
                </div>
                {pickerOpen &&
                    <div id="radar-mode-picker" className="radar-narrow radar-mode-picker" onKeyDown={event => event.key === 'Escape' && setPickerOpen(false)}>
                        {modeGroups}
                    </div>}
                <div className="radar-narrow radar-overlay-bottom">
                    {slider}
                    <div className="controls">
                        {areaButtons}
                        {playButtons}
                    </div>
                </div>
                <div className="radar-loading-status" role="status">
                    {loading &&
                        <span className="radar-loading">
                            <span className="radar-spinner" aria-hidden="true" />
                            Loading {mode.label.toLowerCase()}…
                        </span>}
                </div>
            </div>

            {slider && <div className="radar-wide">{slider}</div>}

            <Legend key={mode.id} mode={mode} unit={unit} hazardKey={hazardKey} />

            <footer className="attribution">
                From <a href="https://www.weather.gov/">NOAA/NWS</a>. {mode.note}
                {mode.noteLink && <> <a href={mode.noteLink.href}>{mode.noteLink.text}</a>.</>}
            </footer>
        </main>
    );
}

function Legend({ mode, unit, hazardKey }: { mode: MapMode; unit: Unit; hazardKey: HazardKey }) {
    if (mode.legend === 'hazards') {
        return <HazardLegend mode={mode} hazardKey={hazardKey} />;
    }

    if (mode.legend === 'temperature') {
        return <TemperatureLegend unit={unit} />;
    }

    if (mode.legend === 'wind') {
        return <WindLegend />;
    }

    if (mode.legendKey) {
        return <KeyedLegend mode={mode} entries={mode.legendKey} />;
    }

    if (mode.swatches) {
        return <SwatchLegend mode={mode} />;
    }

    if (mode.scale) {
        return <ScaleLegend label={mode.label} scale={mode.scale} />;
    }

    return <img className="radar-legend" src={legendUrl(mode)} alt={`${mode.label} colour scale`} />;
}

function ScaleLegend({ label, scale }: { label: string; scale: LegendScale }) {
    return (
        <figure className="scale-legend" aria-label={`${label} colour scale: ${scale.start} to ${scale.end}`}>
            <div className="scale-legend-bar" style={{ background: `linear-gradient(to right, ${scale.colours.join(', ')})` }} />
            <div className="scale-legend-labels" aria-hidden="true">
                <span>← {scale.start}</span>
                <span>{scale.end} →</span>
            </div>
        </figure>
    );
}

// NOAA's legend image with a zone over each equal block, which names its colour on
// hover or keyboard focus, and stays named after a tap so it works on touch screens.
function KeyedLegend({ mode, entries }: { mode: MapMode; entries: LegendKeyEntry[] }) {
    const [hovered, setHovered] = useState<number>();
    const [pinned, setPinned] = useState<number>();
    const active = hovered ?? pinned;
    const entry = active === undefined ? undefined : entries[active];
    const width = 100 / entries.length;

    function tooltipClass(index: number) {
        if (index === 0) {
            return 'legend-key-tooltip start';
        }

        return index === entries.length - 1 ? 'legend-key-tooltip end' : 'legend-key-tooltip';
    }

    return (
        <div className="legend-key">
            <div className="legend-key-image">
                <img className="radar-legend" src={legendUrl(mode)} alt="" />
                {entries.map((candidate, index) =>
                    <button
                        key={candidate.code}
                        type="button"
                        className="legend-key-zone"
                        style={{ left: `${index * width}%`, width: `${width}%` }}
                        aria-label={`${candidate.code}: ${candidate.label}`}
                        aria-pressed={pinned === index}
                        onMouseEnter={() => setHovered(index)}
                        onMouseLeave={() => setHovered(undefined)}
                        onFocus={() => setHovered(index)}
                        onBlur={() => setHovered(undefined)}
                        onClick={() => setPinned(pinned === index ? undefined : index)}>
                        {active === index && <span className={tooltipClass(index)} aria-hidden="true">{candidate.label}</span>}
                    </button>
                )}
            </div>
            <p className="legend-key-caption" aria-live="polite">
                {entry
                    ? <><strong>{entry.code}, {entry.label}:</strong> {entry.description}</>
                    : 'Point at or tap a colour to see what it means.'}
            </p>
        </div>
    );
}

// The service's own legend swatches, labelled. A failed load only drops the key: the
// note still says what the map shows.
function SwatchLegend({ mode }: { mode: MapMode }) {
    const [swatches, setSwatches] = useState<Swatch[]>();
    const [failed, setFailed] = useState(false);

    useEffect(() => {
        const controller = new AbortController();
        fetchSwatches(mode, controller.signal)
            .then(setSwatches)
            .catch(() => {
                if (!controller.signal.aborted) {
                    setFailed(true);
                }
            });

        return () => controller.abort();
    }, [mode]);

    if (failed) {
        return <p className="error">The {mode.label.toLowerCase()} key couldn't be loaded.</p>;
    }

    if (!swatches) {
        return null;
    }

    return (
        <figure className="wind-legend" aria-label={`${mode.label} key`}>
            <figcaption>{mode.swatches!.caption}</figcaption>
            <ul>
                {swatches.map(swatch =>
                    <li key={swatch.label}>
                        <img className="wind-legend-swatch" src={swatch.image} alt="" />
                        {swatch.label}
                    </li>
                )}
            </ul>
        </figure>
    );
}

// The warnings in view by colour, over the scale for the mode's own layer.
function HazardLegend({ mode, hazardKey }: { mode: MapMode; hazardKey: HazardKey }) {
    const { names, failed, complete } = hazardKey;
    return (
        <>
            <figure className="wind-legend hazard-legend" aria-label="Warning colour key">
                <figcaption>Warnings, watches and advisories in view, most urgent first. Where they overlap, the most urgent one's colour shows.</figcaption>
                {failed
                    ? <p className="error" role="alert">The warnings' names couldn't be loaded, so the shaded areas can't be explained now.</p>
                    : !names
                        ? <p role="status">Loading warning names…</p>
                        : names.length === 0
                            ? <p>None in this view.</p>
                            : <ul>
                                {names.map(name =>
                                    <li key={name}>
                                        <span className="hazard-swatch" style={{ '--hazard-colour': hazardColour(name) } as CSSProperties} aria-hidden="true" />
                                        {name}
                                    </li>
                                )}
                            </ul>}
                {!complete && <p className="error" role="status">There are too many in this view to name them all. Zoom in to see the rest.</p>}
            </figure>
            <figure className="wind-legend">
                <figcaption>Lightning strikes</figcaption>
                <img className="radar-legend" src={legendUrl(mode)} alt="Lightning strike density colour scale" />
            </figure>
        </>
    );
}

function WindLegend() {
    return (
        <figure className="wind-legend" aria-label="Wind colour key">
            <figcaption>Sustained wind, mph</figcaption>
            <div className="wind-legend-bar" style={{ background: windShadeGradient() }} aria-hidden="true" />
            <div className="temperature-legend-ticks" aria-hidden="true">
                {[10, 20, 30, 40].map(mph => <span key={mph} style={{ left: `${mph / windShadeMaxMph * 100}%` }}>{mph}</span>)}
            </div>
            <ul>
                {windBands.map(band =>
                    <li key={band.from}>
                        <span className="wind-legend-swatch" style={{ background: band.colour }} aria-hidden="true" />
                        {band.label}
                    </li>
                )}
            </ul>
        </figure>
    );
}

function TemperatureLegend({ unit }: { unit: Unit }) {
    const [steps, setSteps] = useState<TemperatureLegendStep[]>();
    const [failed, setFailed] = useState(false);

    useEffect(() => {
        const controller = new AbortController();
        fetchTemperatureLegend(controller.signal)
            .then(setSteps)
            .catch(() => {
                if (!controller.signal.aborted) {
                    setFailed(true);
                }
            });

        return () => controller.abort();
    }, []);

    if (failed) {
        return <p className="error">The temperature colour scale couldn't be loaded.</p>;
    }

    if (!steps) {
        return null;
    }

    // Ticks fall on round numbers in the chosen unit, placed by their °F value along
    // the bands actually shown, each 1°F wide and labelled by its top.
    const min = steps[0].fahrenheit - 1;
    const max = steps[steps.length - 1].fahrenheit;
    const ticks = unit === 'F'
        ? [0, 20, 40, 60, 80, 100]
        : [-20, -10, 0, 10, 20, 30, 40].map(celsius => celsius * 9 / 5 + 32)

    return (
        <figure className="temperature-legend" aria-label="Temperature colour scale">
            <TemperatureBar steps={steps} />
            <div className="temperature-legend-ticks" aria-hidden="true">
                {ticks.filter(fahrenheit => fahrenheit > min && fahrenheit <= max).map(fahrenheit =>
                    <span key={fahrenheit} style={{ left: `${(fahrenheit - min) / (max - min) * 100}%` }}>
                        {displayTemperature(fahrenheit, unit)}°
                    </span>
                )}
            </div>
        </figure>
    );
}

// One pixel column per 1°F swatch, stretched by the browser into a smooth bar. A row
// of swatch images leaves hairline gaps between them on high-density screens.
function TemperatureBar({ steps }: { steps: TemperatureLegendStep[] }) {
    const canvas = useRef<HTMLCanvasElement>(null);

    useEffect(() => {
        const context = canvas.current?.getContext('2d');
        if (!context) {
            return;
        }

        let cancelled = false;
        const images = steps.map(step => {
            const image = new Image();
            image.src = step.image;
            return image;
        });

        Promise.all(images.map(image => image.decode()))
            .then(() => {
                if (!cancelled) {
                    // Each swatch is a solid square, so its centre is its colour.
                    images.forEach((image, index) => {
                        const size = Math.min(image.naturalWidth, image.naturalHeight);
                        context.drawImage(image, size / 2 - 1, size / 2 - 1, 2, 2, index, 0, 1, 1);
                    });
                }
            })
            .catch(() => {
                // The ticks and note still explain the map without the bar.
            });

        return () => {
            cancelled = true;
        };
    }, [steps]);

    return <canvas ref={canvas} className="temperature-legend-bar" width={steps.length} height={1} aria-hidden="true" />;
}

export default RadarPage;
