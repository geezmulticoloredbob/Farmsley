// Paddock map: satellite imagery with paddock outlines. Leaflet and Leaflet-Geoman are loaded globally from App.razor.
// One map per element; Blazor keeps the returned object and calls its methods.

const australia = { center: [-25.3, 134.0], zoom: 4 };

const style = {
    other: { color: '#ffd54f', weight: 2, fillOpacity: 0.15 },
    editing: { color: '#29b6f6', weight: 3, fillOpacity: 0.25 },
};

/**
 * @param {HTMLElement} element
 * @param {any} dotnet  DotNetObjectReference with OnBoundaryChanged(string|null) and OnPaddockClicked(int)
 * @param {{ paddocks: {id:number, name:string, boundary:string|null}[], editId: number|null }} options
 */
export function create(element, dotnet, options) {
    const L = window.L;
    const map = L.map(element);

    const satellite = L.tileLayer('https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}', {
        maxZoom: 19,
        attribution: 'Imagery &copy; Esri, Maxar, Earthstar Geographics',
    }).addTo(map);
    const streets = L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
        maxZoom: 19,
        attribution: '&copy; OpenStreetMap contributors',
    });
    L.control.layers({ Satellite: satellite, Map: streets }).addTo(map);
    L.control.scale({ imperial: false }).addTo(map);
    map.pm.setGlobalOptions({ snappable: true, allowSelfIntersection: false });

    const others = L.featureGroup().addTo(map);
    let editing = null; // the polygon for the paddock being edited, if it has one
    const editId = options.editId;
    const editName = options.paddocks.find(p => p.id === editId)?.name;

    const report = () => dotnet.invokeMethodAsync('OnBoundaryChanged', editing ? JSON.stringify(editing.toGeoJSON().geometry) : null);

    const makeEditable = layer => {
        editing = layer;
        layer.setStyle(style.editing);
        if (editName) layer.bindTooltip(editName, { permanent: true, direction: 'center', className: 'paddock-label' });
        layer.pm.enable({ allowSelfIntersection: false });
        layer.on('pm:edit', report);
    };

    const drawn = options.paddocks
        .filter(p => p.boundary)
        .map(p => ({ p, layer: L.geoJSON(JSON.parse(p.boundary)).getLayers()[0] }));

    // Leaflet can't add outlines to a map that has no position yet, so set the view first:
    // the paddock being edited, else every drawn paddock, else all of Australia.
    const focus = drawn.find(d => d.p.id === editId)?.layer
        ?? (drawn.length ? L.featureGroup(drawn.map(d => d.layer)) : null);
    if (focus) map.fitBounds(focus.getBounds(), { padding: [20, 20], maxZoom: 17 });
    else map.setView(australia.center, australia.zoom);

    for (const { p, layer } of drawn) {
        if (p.id === editId) {
            layer.addTo(map);
            makeEditable(layer);
        } else {
            layer.setStyle(style.other);
            layer.bindTooltip(p.name, { permanent: true, direction: 'center', className: 'paddock-label' });
            if (editId == null) layer.on('click', () => dotnet.invokeMethodAsync('OnPaddockClicked', p.id));
            layer.addTo(others);
        }
    }

    map.on('pm:create', e => {
        map.pm.disableDraw();
        makeEditable(e.layer);
        report();
    });

    return {
        /** Starts drawing a new outline for the paddock being edited (replacing any existing one). */
        startDrawing() {
            this.clear(false);
            map.pm.enableDraw('Polygon', { templineStyle: style.editing, hintlineStyle: style.editing, pathOptions: style.editing });
        },
        /** Removes the outline for the paddock being edited. */
        clear(notify = true) {
            map.pm.disableDraw();
            if (editing) {
                editing.pm.disable();
                editing.remove();
                editing = null;
                if (notify) report();
            }
        },
        destroy() {
            map.remove();
        },
    };
}
