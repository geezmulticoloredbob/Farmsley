import { COPIES, QUEUE, transact } from './database.js';
import { HERD, callFarmsley, refreshHerd } from './herd-copy.js';

const LOCK = 'farmsley-sync';
const MOST_AT_ONCE = 200;

let stopped = false;
let nextUpdate = null;

function alone(work) {
    return navigator.locks ? navigator.locks.request(LOCK, work) : work();
}

const inOrder = (a, b) =>
    a.entry.date.localeCompare(b.entry.date)
    || a.savedAt.localeCompare(b.savedAt)
    || a.position - b.position;

function addDays(isoDate, days) {
    const [year, month, day] = isoDate.split('-').map(Number);
    return new Date(Date.UTC(year, month - 1, day + days)).toISOString().slice(0, 10);
}

export async function readQueue() {
    const records = await transact([QUEUE], 'readonly', stores => {
        const request = stores[QUEUE].getAll();
        return () => request.result;
    });
    return records.sort(inOrder);
}

export const animalKey = entry => entry.animalOfflineId ?? entry.animalId;

export function indexAnimals(animals) {
    const index = new Map();
    for (const animal of animals) {
        index.set(animal.id, animal);
        if (animal.offlineId) index.set(animal.offlineId, animal);
    }
    return index;
}

const newAnimalsFirst = records => [
    ...records.filter(record => record.kind === 'animal'),
    ...records.filter(record => record.kind !== 'animal'),
];

export function applyRecords(herd, records) {
    const list = herd.animals.map(animal => ({ ...animal }));
    const animals = indexAnimals(list);
    const onFarm = new Set(herd.statuses.filter(status => status.onFarm).map(status => status.id));
    for (const { kind, entry, savedId } of newAnimalsFirst([...records].sort(inOrder))) {
        if (kind === 'animal') {
            if (animals.has(entry.offlineId)) continue;
            const { date, recordedAt, ...details } = entry;
            const added = {
                ...details,
                id: savedId ?? entry.offlineId,
                paddockId: onFarm.has(entry.statusId) ? entry.paddockId : null,
                withholdingUntil: null,
            };
            list.push(added);
            animals.set(added.id, added).set(added.offlineId, added);
            continue;
        }
        const animal = animals.get(animalKey(entry));
        if (!animal) continue;
        if (kind === 'move') {
            animal.paddockId = entry.toPaddockId;
        } else if (entry.withholdingDays > 0) {
            const until = addDays(entry.date, entry.withholdingDays);
            if (animal.withholdingUntil == null || until > animal.withholdingUntil) animal.withholdingUntil = until;
        }
    }
    return { ...herd, animals: list };
}

export async function addRecords(kind, title, about, entries) {
    const savedAt = new Date().toISOString();
    const groupId = crypto.randomUUID();
    await transact([QUEUE], 'readwrite', stores => {
        entries.forEach(({ animalName, ...entry }, position) => {
            const offlineId = crypto.randomUUID();
            stores[QUEUE].add({
                offlineId, kind, groupId, groupSize: entries.length, title, about, animalName, savedAt, position,
                entry: { offlineId, ...entry, ...(kind === 'treatment' ? {} : { recordedAt: savedAt }) },
            });
        });
    });
    navigator.storage?.persist?.().catch(() => { });
}

export function deleteGroup(groupId) {
    return alone(async () => {
        const queue = await readQueue();
        const records = queue.filter(record => record.groupId === groupId);
        await transact([QUEUE], 'readwrite', stores => {
            for (const record of [...records, ...dependentsOf(records, queue)]) stores[QUEUE].delete(record.offlineId);
        });
        return records.length;
    });
}

export function dependentsOf(records, queue) {
    const added = new Set(records.filter(record => record.kind === 'animal').map(record => record.offlineId));
    return queue.filter(record => added.has(record.entry.animalOfflineId));
}

export function editGroup(groupId, details, changes) {
    return alone(async () => {
        const records = (await readQueue()).filter(record => record.groupId === groupId);
        if (records.length === 0) return 'synced';
        if (records.some(record => record.unsure)) return 'unsure';
        await transact([QUEUE], 'readwrite', stores => {
            for (const { problem, ...record } of records) {
                stores[QUEUE].put({ ...record, ...details, entry: { ...record.entry, ...changes } });
            }
        });
        return 'saved';
    });
}

function changeIfKept(store, record, changes) {
    const request = store.get(record.offlineId);
    request.onsuccess = () => {
        if (request.result && !stopped) store.put({ ...request.result, ...changes });
    };
}

function markSending(records) {
    return transact([QUEUE], 'readwrite', stores => {
        for (const record of records) changeIfKept(stores[QUEUE], record, { unsure: true });
    });
}

function settle(records, results) {
    const outcomes = new Map(results.map(result => [result.offlineId, result]));
    return transact([COPIES, QUEUE], 'readwrite', stores => {
        if (stopped) return;
        const saved = [];
        for (const record of records) {
            const result = outcomes.get(record.offlineId);
            if (result?.outcome === 'accepted' || result?.outcome === 'duplicate') {
                stores[QUEUE].delete(record.offlineId);
                if (result.id != null && !result.message) saved.push({ ...record, savedId: result.id });
            } else if (result?.outcome === 'rejected') {
                changeIfKept(stores[QUEUE], record, { unsure: false, problem: result.message ?? 'Farmsley refused it.' });
            }
        }
        const request = stores[COPIES].get(HERD);
        request.onsuccess = () => {
            if (request.result && saved.length > 0) stores[COPIES].put(applyRecords(request.result, saved), HERD);
        };
    });
}

async function sendQueue() {
    const waiting = newAnimalsFirst(await readQueue());
    if (waiting.length === 0) return null;

    const { data: token, problem } = await callFarmsley('/api/offline/token');
    if (problem) return problem;

    for (let start = 0; start < waiting.length; start += MOST_AT_ONCE) {
        const records = waiting.slice(start, start + MOST_AT_ONCE);
        const entriesOf = kind => records.filter(record => record.kind === kind).map(record => record.entry);
        await markSending(records);
        const { data, problem } = await callFarmsley('/api/offline/sync', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': token.token },
            body: JSON.stringify({ animals: entriesOf('animal'), treatments: entriesOf('treatment'), moves: entriesOf('move') }),
        });
        if (problem) return problem;
        if (!Array.isArray(data?.results)) return 'unavailable';
        await settle(records, data.results);
    }
    return null;
}

async function sendThenRefresh() {
    const problem = await sendQueue().catch(() => 'unavailable');
    if (problem === 'no-signal' || problem === 'signed-out') return problem;
    const refreshed = await refreshHerd(() => stopped);
    return problem && refreshed === 'saved' ? 'not-sent' : refreshed;
}

export function update() {
    nextUpdate ??= alone(() => {
        nextUpdate = null;
        return stopped ? 'signed-out' : sendThenRefresh();
    });
    return nextUpdate;
}

export function forgetEverything() {
    stopped = true;
    return transact([COPIES, QUEUE], 'readwrite', stores => {
        stores[COPIES].clear();
        stores[QUEUE].clear();
    });
}

export function keepUpdating(run) {
    window.addEventListener('online', () => run({ prompted: true }));
    document.addEventListener('visibilitychange', () => {
        if (document.visibilityState === 'visible') run({ prompted: false });
    });
    setInterval(async () => {
        if (document.visibilityState !== 'visible' || !navigator.onLine) return;
        if ((await readQueue().catch(() => [])).length > 0) run({ prompted: false });
    }, 60000);
}

export function describeQueue(records) {
    const refused = records.filter(record => record.problem).length;
    const waiting = records.length - refused;
    return [waiting > 0 && `${waiting} waiting to sync`, refused > 0 && `${refused} ${refused === 1 ? 'needs' : 'need'} attention`].filter(Boolean).join(', ');
}
