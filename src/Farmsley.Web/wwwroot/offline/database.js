const DATABASE = 'farmsley';
const VERSION = 2;
export const COPIES = 'copies';
export const QUEUE = 'queue';

function openDatabase() {
    return new Promise((resolve, reject) => {
        const request = indexedDB.open(DATABASE, VERSION);
        request.onupgradeneeded = () => {
            const database = request.result;
            if (!database.objectStoreNames.contains(COPIES)) database.createObjectStore(COPIES);
            if (!database.objectStoreNames.contains(QUEUE)) database.createObjectStore(QUEUE, { keyPath: 'offlineId' });
        };
        request.onsuccess = () => {
            request.result.onversionchange = () => request.result.close();
            resolve(request.result);
        };
        request.onerror = () => reject(request.error);
    });
}

export async function transact(names, mode, work) {
    const database = await openDatabase();
    try {
        return await new Promise((resolve, reject) => {
            const transaction = database.transaction(names, mode, { durability: 'strict' });
            let read;
            transaction.oncomplete = () => resolve(read?.());
            transaction.onerror = transaction.onabort = () => reject(transaction.error);
            read = work(Object.fromEntries(names.map(name => [name, transaction.objectStore(name)])));
        });
    } finally {
        database.close();
    }
}
