import { readHerd, refreshHerd } from './herd-copy.js';

const MOST_RESULTS = 100;
const OLD_AFTER = 24 * 60 * 60 * 1000;

const CONNECTION = {
    'saved': 'You have signal. This copy is up to date.',
    'signed-out': 'You’re logged out. Open the full app and log in to update this copy.',
    'no-signal': 'No signal. You can still look up the herd.',
    'unavailable': 'Can’t reach Farmsley right now. You can still look up the herd.',
    'not-saved': 'This phone couldn’t save a new copy. It may be out of space.',
};

const page = Object.fromEntries(
    ['connection', 'copied', 'lookup', 'search', 'count', 'results', 'animal'].map(id => [id, document.getElementById(id)]));

let herd = null;
let animals = new Map();
let names = { paddocks: new Map(), breeds: new Map(), statuses: new Map() };

function element(tag, text, className) {
    const node = document.createElement(tag);
    if (text != null) node.textContent = text;
    if (className) node.className = className;
    return node;
}

function animalLink(animal, text) {
    const link = element('a', text);
    link.href = `#animal-${animal.id}`;
    return link;
}

const byId = items => new Map(items.map(item => [item.id, item]));

function localToday() {
    const now = new Date();
    const two = number => String(number).padStart(2, '0');
    return `${now.getFullYear()}-${two(now.getMonth() + 1)}-${two(now.getDate())}`;
}

function formatDate(isoDate) {
    const [year, month, day] = isoDate.split('-').map(Number);
    return new Date(year, month - 1, day).toLocaleDateString('en-AU', { day: 'numeric', month: 'short', year: 'numeric' });
}

function formatTime(isoTime) {
    return new Date(isoTime).toLocaleString('en-AU', { day: 'numeric', month: 'short', year: 'numeric', hour: 'numeric', minute: '2-digit' });
}

const displayName = animal => animal.name?.trim() ? `${animal.tag} (${animal.name})` : animal.tag;
const displayClass = animal => animal.class === 'Calf' && animal.calfType ? `Calf – ${animal.calfType}` : animal.class;
const isOnFarm = animal => names.statuses.get(animal.statusId)?.onFarm ?? false;
const isWithheld = animal => animal.withholdingUntil != null && localToday() < animal.withholdingUntil;

function findAnimals(text) {
    const wanted = text.trim().toLowerCase();
    if (!wanted) return herd.animals.filter(isOnFarm);

    const rank = animal => {
        const tag = animal.tag.toLowerCase();
        const name = (animal.name ?? '').toLowerCase();
        if (tag === wanted || name === wanted) return 0;
        if (tag.startsWith(wanted) || name.startsWith(wanted)) return 1;
        return tag.includes(wanted) || name.includes(wanted) ? 2 : -1;
    };
    return herd.animals
        .map(animal => ({ animal, rank: rank(animal), offFarm: isOnFarm(animal) ? 0 : 1 }))
        .filter(match => match.rank >= 0)
        .sort((a, b) => a.rank - b.rank || a.offFarm - b.offFarm)
        .map(match => match.animal);
}

function showResults() {
    const found = findAnimals(page.search.value);
    const shown = found.slice(0, MOST_RESULTS);
    const searching = page.search.value.trim() !== '';

    page.count.textContent = found.length === 0
        ? (searching ? 'No animals match.' : 'No animals on the farm in this copy.')
        : `${found.length} ${found.length === 1 ? 'animal' : 'animals'}${searching ? '' : ' on the farm'}`
            + (found.length > shown.length ? `. Showing the first ${shown.length}; search to narrow it down.` : '');

    page.results.replaceChildren(...shown.map(animal => {
        const status = names.statuses.get(animal.statusId)?.name;
        const where = isOnFarm(animal) ? names.paddocks.get(animal.paddockId)?.name : status;
        const link = animalLink(animal);
        link.append(
            element('strong', displayName(animal)),
            element('span', [displayClass(animal), where].filter(Boolean).join(' · '), 'summary'));
        if (isWithheld(animal)) {
            link.append(element('span', `In withholding until ${formatDate(animal.withholdingUntil)}`, 'warning'));
        }
        const item = element('li');
        item.append(link);
        return item;
    }));
}

function showAnimal(animal) {
    const back = element('a', '‹ Back to the herd', 'back');
    back.href = '#herd';
    const content = [back, element('h1', displayName(animal))];

    if (isWithheld(animal)) {
        content.push(element('p', `In withholding until ${formatDate(animal.withholdingUntil)}. Do not send to slaughter.`, 'alert'));
    }

    const details = element('dl');
    const add = (label, value) => {
        const definition = element('dd');
        definition.append(value ?? '—');
        details.append(element('dt', label), definition);
    };
    const parent = id => animals.has(id) ? animalLink(animals.get(id), displayName(animals.get(id))) : null;
    const status = names.statuses.get(animal.statusId);

    add('Status', status && `${status.name} (${status.onFarm ? 'on farm' : 'off farm'})`);
    add('Class', displayClass(animal));
    if (animal.class === 'Cow' || animal.class === 'Heifer') add('Pregnant', animal.isPregnant ? 'Yes' : 'No');
    add('Breed', names.breeds.get(animal.breedId)?.name);
    add('Born', animal.birthDate && formatDate(animal.birthDate));
    add('Dam', parent(animal.damId));
    add('Sire', parent(animal.sireId));
    add('Paddock', names.paddocks.get(animal.paddockId)?.name);
    content.push(details);

    if (animal.notes?.trim()) content.push(element('h2', 'Notes'), element('p', animal.notes, 'notes'));
    page.animal.replaceChildren(...content);
}

function show() {
    if (!herd) {
        page.copied.textContent = 'There’s no copy of the herd on this phone yet. Open the full app with signal and log in, and it saves one.';
        page.lookup.hidden = page.animal.hidden = true;
        return;
    }

    const old = Date.now() - new Date(herd.copiedAt) > OLD_AFTER;
    page.copied.textContent = `Copy from ${formatTime(herd.copiedAt)}.`
        + (old ? ' Changes since then, including new treatments and withholding, aren’t shown.' : '');
    page.copied.classList.toggle('old', old);

    const animal = animals.get(Number(location.hash.match(/^#animal-(\d+)$/)?.[1]));
    page.lookup.hidden = Boolean(animal);
    page.animal.hidden = !animal;
    if (animal) showAnimal(animal);
    else showResults();
}

async function load() {
    herd = await readHerd().catch(() => null) ?? null;
    if (herd) {
        animals = byId(herd.animals);
        names = { paddocks: byId(herd.paddocks), breeds: byId(herd.breeds), statuses: byId(herd.statuses) };
    }
    show();
}

async function refresh() {
    const outcome = await refreshHerd();
    if (outcome === 'saved') await load();
    page.connection.textContent = !herd && (outcome === 'no-signal' || outcome === 'unavailable')
        ? 'Can’t reach Farmsley right now.'
        : CONNECTION[outcome];
}

let listScroll = 0;
page.results.addEventListener('click', () => listScroll = window.scrollY);
page.search.addEventListener('input', () => herd && showResults());
window.addEventListener('hashchange', () => {
    show();
    window.scrollTo(0, page.animal.hidden ? listScroll : 0);
});
window.addEventListener('online', refresh);
window.addEventListener('offline', () => page.connection.textContent = CONNECTION['no-signal']);
document.addEventListener('visibilitychange', () => {
    if (document.visibilityState !== 'visible') return;
    show();
    refresh();
});

await load();
await refresh();
