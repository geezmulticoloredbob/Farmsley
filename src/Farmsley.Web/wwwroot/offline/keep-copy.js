import { forgetHerd, refreshHerd } from './herd-copy.js';

const REFRESH_AFTER = 5 * 60 * 1000;
const LONGEST_LOGOUT_WAIT = 2000;

let lastSaved = 0;
let refreshing = false;

async function refresh() {
    if (refreshing || Date.now() - lastSaved < REFRESH_AFTER) return;
    refreshing = true;
    try {
        if (await refreshHerd() === 'saved') lastSaved = Date.now();
    } finally {
        refreshing = false;
    }
}

refresh();
window.addEventListener('online', refresh);
document.addEventListener('visibilitychange', () => {
    if (document.visibilityState === 'visible') refresh();
});

document.addEventListener('submit', async event => {
    const form = event.target;
    if (new URL(form.action).pathname !== '/Account/Logout') return;
    event.preventDefault();
    const wait = new Promise(resolve => setTimeout(resolve, LONGEST_LOGOUT_WAIT));
    await Promise.race([forgetHerd().catch(() => { }), wait]);
    form.submit();
}, true);
