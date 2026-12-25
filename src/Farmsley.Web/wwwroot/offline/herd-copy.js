const DATABASE = 'farmsley';
const STORE = 'copies';
const KEY = 'herd';

let stopped = false;

function openDatabase() {
    return new Promise((resolve, reject) => {
        const request = indexedDB.open(DATABASE, 1);
        request.onupgradeneeded = () => request.result.createObjectStore(STORE);
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
    });
}

async function inStore(mode, action) {
    const database = await openDatabase();
    try {
        return await new Promise((resolve, reject) => {
            const transaction = database.transaction(STORE, mode);
            const request = action(transaction.objectStore(STORE));
            transaction.oncomplete = () => resolve(request?.result);
            transaction.onerror = () => reject(transaction.error);
            transaction.onabort = () => reject(transaction.error);
        });
    } finally {
        database.close();
    }
}

export const readHerd = () => inStore('readonly', store => store.get(KEY));

export async function refreshHerd() {
    let response;
    let herd;
    try {
        response = await fetch('/api/offline/herd', { cache: 'no-store' });
        if (response.status === 401) return 'signed-out';
        if (!response.ok) return 'unavailable';
        herd = await response.json();
    } catch {
        return response ? 'unavailable' : 'no-signal';
    }
    if (!Array.isArray(herd?.animals)) return 'unavailable';
    try {
        await inStore('readwrite', store => stopped ? undefined : store.put(herd, KEY));
        return 'saved';
    } catch {
        return 'not-saved';
    }
}

export function forgetHerd() {
    stopped = true;
    return inStore('readwrite', store => store.delete(KEY));
}
