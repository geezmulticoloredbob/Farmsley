import { describeQueue, forgetEverything, keepUpdating, readQueue, update } from './queue.js';

const REFRESH_AFTER = 5 * 60 * 1000;
const LONGEST_LOGOUT_WAIT = 2000;

let lastSaved = 0;

async function showWaiting() {
    const records = await readQueue().catch(() => []);
    const banner = document.getElementById('waiting-to-sync');
    if (banner) {
        banner.textContent = describeQueue(records);
        banner.hidden = records.length === 0;
    }
    return records.length;
}

async function run() {
    const waiting = await showWaiting();
    if (waiting === 0 && Date.now() - lastSaved < REFRESH_AFTER) return;
    if (await update() === 'saved') lastSaved = Date.now();
    await showWaiting();
}

run();
keepUpdating(run);

const orGiveUp = (work, fallback) => Promise.race([
    work.catch(() => fallback),
    new Promise(resolve => setTimeout(resolve, LONGEST_LOGOUT_WAIT, fallback)),
]);

document.addEventListener('submit', async event => {
    const form = event.target;
    if (new URL(form.action).pathname !== '/Account/Logout') return;
    event.preventDefault();
    const records = await orGiveUp(readQueue(), []);
    if (records.length > 0 && !confirm(
        `${records.length} ${records.length === 1 ? 'entry hasn’t' : 'entries haven’t'} synced yet and will be deleted if you log out. Log out anyway?`)) return;
    await orGiveUp(forgetEverything());
    form.submit();
}, true);
