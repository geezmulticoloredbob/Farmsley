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

function submitAgain(action, fields) {
    const form = document.createElement('form');
    form.method = 'post';
    form.action = action;
    form.hidden = true;
    for (const [name, value] of fields) {
        const input = document.createElement('input');
        input.name = name;
        input.value = value;
        form.append(input);
    }
    document.body.append(form);
    form.submit();
}

document.addEventListener('submit', async event => {
    const { action } = event.target;
    if (new URL(action).pathname !== '/Account/Logout') return;
    event.preventDefault();
    const fields = [...new FormData(event.target)];
    const records = await orGiveUp(readQueue(), []);
    if (records.length > 0 && !confirm(
        `${records.length} ${records.length === 1 ? 'entry hasn’t' : 'entries haven’t'} synced yet and will be deleted if you log out. Log out anyway?`)) return;
    await orGiveUp(forgetEverything());
    submitAgain(action, fields);
}, true);
