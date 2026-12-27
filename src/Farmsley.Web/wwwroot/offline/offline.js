import { ORIGINS, animalForm, countAnimals, editRecordForm, element, localToday, recordForm } from './forms.js';
import { readHerd } from './herd-copy.js';
import { animalKey, applyRecords, deleteGroup, dependentsOf, describeQueue, indexAnimals, keepUpdating, readQueue, update } from './queue.js';

const MOST_RESULTS = 100;
const OLD_AFTER = 24 * 60 * 60 * 1000;

const CONNECTION = {
    'saved': 'You have signal. This copy is up to date.',
    'signed-out': 'You’re logged out. Open the full app and log in to sync and update this copy.',
    'no-signal': 'No signal. You can still look up the herd, add animals, and record treatments and moves.',
    'unavailable': 'Can’t reach Farmsley right now. You can still look up the herd, add animals, and record treatments and moves.',
    'not-sent': 'You have signal, but the waiting entries couldn’t be sent. They’re safe here, and this will keep trying.',
    'not-saved': 'This phone couldn’t save a new copy. It may be out of space.',
};

const page = Object.fromEntries(
    ['connection', 'copied', 'notice', 'waiting', 'lookup', 'search', 'count', 'results', 'view'].map(id => [id, document.getElementById(id)]));

let herd = null;
let queue = [];
let openForm = null;
let noticeAfterNavigating = '';
let animals = new Map();
let names = { paddocks: new Map(), breeds: new Map(), statuses: new Map() };

function animalLink(animal, text) {
    const link = element('a', text);
    link.href = `#animal-${animal.id}`;
    return link;
}

const byId = items => new Map(items.map(item => [item.id, item]));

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
const waitingFor = animal => queue.filter(({ kind, entry }) => kind === 'animal'
    ? entry.offlineId === animal.offlineId
    : animals.get(animalKey(entry)) === animal);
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
        : `${countAnimals(found.length)}${searching ? '' : ' on the farm'}`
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
        if (waitingFor(animal).length > 0) link.append(element('span', 'Waiting to sync', 'summary pending'));
        const item = element('li');
        item.append(link);
        return item;
    }));
}

function buttonLink(href, text) {
    const link = element('a', text, 'button');
    link.href = href;
    return link;
}

function backLink(href, text) {
    const link = element('a', text, 'back');
    link.href = href;
    return link;
}

function showAnimal(animal) {
    const content = [backLink('#herd', '‹ Back to the herd'), element('h1', displayName(animal))];
    const waiting = waitingFor(animal);

    if (isWithheld(animal)) {
        content.push(element('p', `In withholding until ${formatDate(animal.withholdingUntil)}. Do not send to slaughter.`, 'alert'));
    }

    if (isOnFarm(animal)) {
        const actions = element('p', null, 'actions');
        actions.append(buttonLink(`#treat-${animal.id}`, 'Add treatment'), buttonLink(`#move-${animal.id}`, 'Move'));
        content.push(actions);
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
    add('Origin', ORIGINS[animal.origin]);
    if (animal.purchaseDate) add('Purchase date', formatDate(animal.purchaseDate));
    add('Dam', parent(animal.damId));
    add('Sire', parent(animal.sireId));
    const moving = waiting.some(record => record.kind === 'move');
    const paddock = names.paddocks.get(animal.paddockId)?.name;
    add('Paddock', moving ? `${paddock ?? 'Off farm'} (waiting to sync)` : paddock);
    content.push(details);

    if (waiting.length > 0) {
        const list = element('ul');
        list.append(...waiting.map(record => element('li', `${record.title}, ${formatDate(record.entry.date)}`)));
        content.push(element('h2', 'Waiting to sync'), list);
    }

    if (animal.notes?.trim()) content.push(element('h2', 'Notes'), element('p', animal.notes, 'notes'));
    page.view.replaceChildren(...content);
}

function groupQueue() {
    const groups = new Map();
    for (const record of queue) groups.set(record.groupId, [...(groups.get(record.groupId) ?? []), record]);
    return groups;
}

const nameOf = record => {
    const animal = record.kind !== 'animal' && animals.get(animalKey(record.entry));
    return animal ? displayName(animal) : record.animalName;
};

function groupCard(groupId, records) {
    const card = element('div', null, 'group');
    const [first] = records;
    const about = first.groupSize === 1 ? nameOf(first) : first.about;
    const unsure = records.some(record => record.unsure);
    card.append(element('strong', first.title), element('span', `${about} · ${formatDate(first.entry.date)}`, 'summary'));
    if (records.length < first.groupSize) card.append(element('span', `${records.length} left to sync`, 'summary'));
    for (const record of records.filter(record => record.problem)) {
        card.append(element('span', `${nameOf(record)}: ${record.problem}`, 'warning'));
    }
    if (unsure) {
        card.append(element('span', 'The last sync was cut off, so Farmsley may already have this. It checks at the next sync, and you can’t edit it until then.', 'summary'));
    }

    const actions = element('p', null, 'actions');
    if (!unsure) actions.append(buttonLink(`#edit-${groupId}`, 'Edit'));
    const remove = element('button', 'Delete', 'button delete');
    remove.addEventListener('click', async () => {
        const others = dependentsOf(records, queue).length;
        const question = `Delete “${first.title}” for ${about}?`
            + (others > 0 ? ` This also deletes ${others} ${others === 1 ? 'entry' : 'entries'} recorded for it.` : '')
            + (unsure
                ? ' Farmsley may already have saved it. This only removes it from this phone.'
                : ' It hasn’t been saved in Farmsley.');
        if (!confirm(question)) return;
        remove.disabled = true;
        const deleted = await deleteGroup(groupId).catch(() => -1);
        say(deleted > 0 ? 'Deleted.' : deleted === 0 ? 'That had already synced, so it wasn’t deleted.' : 'This phone couldn’t delete it.');
        await load();
    });
    actions.append(remove);
    card.append(actions);
    return card;
}

function showWaiting() {
    const groups = [...groupQueue()];
    const needsAttention = ([, records]) => records.some(record => record.problem);
    const isNewAnimal = ([, [record]]) => record.kind === 'animal';
    const refused = groups.filter(needsAttention).sort((a, b) => isNewAnimal(b) - isNewAnimal(a));
    const waiting = groups.filter(group => !needsAttention(group));
    const content = [backLink('#herd', '‹ Back to the herd'), element('h1', 'Not synced yet')];
    content.push(element('p', groups.length === 0
        ? 'Nothing is waiting. Everything recorded on this phone has synced.'
        : 'These are only on this phone until they sync. Farmsley has to be open, with signal.'));

    if (groups.length > 0) {
        const sync = element('button', 'Sync now', 'button');
        sync.addEventListener('click', async () => {
            sync.disabled = true;
            sync.textContent = 'Syncing…';
            await refresh();
        });
        content.push(sync);
    }
    if (refused.length > 0) {
        content.push(
            element('h2', 'Needs attention'),
            element('p', 'Farmsley couldn’t save these. Edit them to fix the problem, or delete them.', 'summary'),
            ...refused.map(group => groupCard(...group)));
    }
    if (waiting.length > 0) {
        content.push(element('h2', 'Waiting to sync'), ...waiting.map(group => groupCard(...group)));
    }
    page.view.replaceChildren(...content);
}

function say(text) {
    page.notice.textContent = text;
    page.notice.hidden = !text;
}

const ID = '\\d+|[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}';
const ROUTE = new RegExp(`^#([a-z-]+?)(?:-(${ID}))?$`);

function currentRoute() {
    const [, name = 'herd', id] = location.hash.match(ROUTE) ?? [];
    return { name, id, animal: animals.get(/^\d+$/.test(id) ? Number(id) : id) };
}

function openAs(form, { home, heading, summary, problems = [] }) {
    openForm = { hash: location.hash, ...form };
    page.view.replaceChildren(...[
        backLink(home, '‹ Cancel'),
        element('h1', heading),
        summary && element('p', summary, 'summary'),
        ...problems.map(problem => element('p', problem, 'warning')),
        openForm.form,
    ].filter(Boolean));
}

const goHomeAfterSaving = (home, notice) => async count => {
    await load();
    noticeAfterNavigating = notice(count);
    location.replace(home);
    refresh();
};

const SYNCS = 'It syncs when there’s signal.';
const getHerd = () => herd;

function showRecordForm(kind, animal) {
    const home = animal ? `#animal-${animal.id}` : '#herd';
    const action = kind === 'move' ? 'Move' : 'Treat';
    openAs(recordForm({
        kind, animalId: animal?.id, getHerd, displayName,
        onSaved: goHomeAfterSaving(home, count => `Saved on this phone${count > 1 ? ` for ${countAnimals(count)}` : ''}. ${SYNCS}`),
    }), {
        home,
        heading: animal ? `${action} ${displayName(animal)}` : `${action} a whole paddock`,
        summary: animal ? null : 'Uses this phone’s copy of who’s in each paddock.',
    });
}

function showNewAnimalForm() {
    openAs(animalForm({ getHerd, displayName, onSaved: goHomeAfterSaving('#herd', () => `Saved on this phone. ${SYNCS}`) }), {
        home: '#herd',
        heading: 'Add animal',
    });
}

function showEditForm(records) {
    const [record] = records;
    const onSaved = goHomeAfterSaving('#waiting', () => `Changes saved on this phone. ${SYNCS}`);
    openAs(record.kind === 'animal'
        ? animalForm({ record, getHerd, displayName, onSaved })
        : editRecordForm({ record, getHerd, onSaved }), {
        home: '#waiting',
        heading: record.kind === 'animal' ? 'Edit new animal' : `Edit ${record.title}`,
        summary: records.length > 1 ? `Changes all ${records.length} entries still on this phone.` : nameOf(record),
        problems: [...new Set(records.map(entry => entry.problem).filter(Boolean))],
    });
}

function formFor({ name, id, animal }) {
    const kind = { 'treat': 'treatment', 'treat-paddock': 'treatment', 'move': 'move', 'move-paddock': 'move' }[name];
    if (kind && name.endsWith('-paddock')) return () => showRecordForm(kind, null);
    if (kind && animal && isOnFarm(animal)) return () => showRecordForm(kind, animal);
    if (name === 'add') return showNewAnimalForm;
    const records = name === 'edit' ? groupQueue().get(id) : null;
    return records && !records.some(record => record.unsure) ? () => showEditForm(records) : null;
}

function showRoute() {
    if (openForm?.hash === location.hash) return openForm.refresh();
    openForm = null;
    const route = currentRoute();
    const showForm = formFor(route);
    const isWaiting = route.name === 'waiting' || route.name === 'edit';
    const showsView = Boolean(showForm || isWaiting || (route.name === 'animal' && route.animal));
    page.lookup.hidden = showsView;
    page.view.hidden = !showsView;
    if (showForm) showForm();
    else if (isWaiting) showWaiting();
    else if (showsView) showAnimal(route.animal);
    else showResults();
}

function show() {
    page.waiting.textContent = describeQueue(queue);
    page.waiting.hidden = queue.length === 0;
    if (!herd) {
        page.copied.textContent = 'There’s no copy of the herd on this phone yet. Open the full app with signal and log in, and it saves one.';
        page.lookup.hidden = page.view.hidden = true;
        return;
    }

    const old = Date.now() - new Date(herd.copiedAt) > OLD_AFTER;
    page.copied.textContent = `Copy from ${formatTime(herd.copiedAt)}.`
        + (old ? ' Changes since then, including new treatments and withholding, aren’t shown.' : '');
    page.copied.classList.toggle('old', old);

    showRoute();
}

async function load() {
    const [copy, records] = await Promise.all([readHerd().catch(() => null), readQueue().catch(() => [])]);
    queue = records;
    herd = copy ? applyRecords(copy, records) : null;
    if (herd) {
        animals = indexAnimals(herd.animals);
        names = { paddocks: byId(herd.paddocks), breeds: byId(herd.breeds), statuses: byId(herd.statuses) };
    }
    show();
}

async function refresh() {
    const outcome = await update().catch(() => 'unavailable');
    await load();
    page.connection.textContent = !herd && (outcome === 'no-signal' || outcome === 'unavailable')
        ? 'Can’t reach Farmsley right now.'
        : CONNECTION[outcome];
}

let listScroll = 0;
page.results.addEventListener('click', () => listScroll = window.scrollY);
page.search.addEventListener('input', () => herd && showResults());
window.addEventListener('hashchange', () => {
    say(noticeAfterNavigating);
    noticeAfterNavigating = '';
    show();
    window.scrollTo(0, page.view.hidden ? listScroll : 0);
});
window.addEventListener('offline', () => page.connection.textContent = CONNECTION['no-signal']);
keepUpdating(async () => {
    await load();
    await refresh();
});

await load();
await refresh();
