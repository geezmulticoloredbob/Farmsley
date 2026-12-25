import { COPIES, transact } from './database.js';

export const HERD = 'herd';
const LONGEST_WAIT = 60000;

export function readHerd() {
    return transact([COPIES], 'readonly', stores => {
        const request = stores[COPIES].get(HERD);
        return () => request.result;
    });
}

export async function callFarmsley(path, options = {}) {
    let response;
    try {
        response = await fetch(path, { cache: 'no-store', signal: AbortSignal.timeout(LONGEST_WAIT), ...options });
        if (response.status === 401) return { problem: 'signed-out' };
        if (!response.ok) return { problem: 'unavailable' };
        return { data: await response.json() };
    } catch {
        return { problem: response ? 'unavailable' : 'no-signal' };
    }
}

export async function refreshHerd(isStopped) {
    const { data, problem } = await callFarmsley('/api/offline/herd');
    if (problem) return problem;
    if (!Array.isArray(data?.animals)) return 'unavailable';
    try {
        await transact([COPIES], 'readwrite', stores => {
            if (!isStopped()) stores[COPIES].put(data, HERD);
        });
        return 'saved';
    } catch {
        return 'not-saved';
    }
}
