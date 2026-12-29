# Using Farmsley with no signal

Farmsley's phone app keeps working in paddocks with no signal. You can look up the herd and record treatments, moves
and new animals. What you record waits on the phone and is sent to Farmsley when there's signal again.

- [Set up a phone](#set-up-a-phone)
- [Look up the herd](#look-up-the-herd)
- [Record with no signal](#record-with-no-signal)
- [Syncing](#syncing)
- [Needs attention](#needs-attention)
- [Good to know](#good-to-know)
- [Something's not right](#somethings-not-right)
- [How it works](#how-it-works)
- [Testing](#testing)

## Set up a phone

Do this once on each phone, somewhere with signal.

1. **Install the app.** On iPhone, open https://farmsley.azurewebsites.net in Safari, tap **Share**, then
   **Add to Home Screen**. On Android, open it in Chrome and tap **Install app** (or **Add to Home screen** in the menu).
2. **Open the installed app and log in**, with **Remember me** ticked (it starts ticked). That keeps you logged in for
   14 days.
3. **Wait for the dashboard to load.** The phone saves its copy of the herd then.

On iPhone, log in inside the installed app, not just in Safari. The installed app has its own storage, separate from
Safari's.

## Look up the herd

With no signal, opening Farmsley shows the **Offline herd** page instead of an error. You can also open it any time from
**Offline herd** in the menu. If signal drops while you're using the full app, the "Rejoining the server" screen has a
**Look up the herd offline** link.

- **Search** by tag or name. Sold and dead animals show up in searches, with their status. With nothing typed, the list
  shows the animals on the farm.
- **Tap an animal** to see its class, breed, birth date, origin, paddock, status, dam and sire, and notes.
- **Withholding warnings** show on the list and on the animal's page, and clear on the right day even if the copy is old.
- **"Copy from …"** at the top says when the copy was taken. After 24 hours it turns yellow, because treatments and moves
  made since then on other phones or computers aren't in it.

The copy is updated each time Farmsley is opened with signal and you're logged in, and again when signal returns.

## Record with no signal

All of these are on the Offline herd page and work with or without signal:

- **Add treatment** and **Move** on an on-farm animal's page.
- **Treat a paddock** and **Move a paddock** on the lookup page. They use the phone's copy of who's in each paddock, and
  the Save button says how many animals it will save.
- **Add animal**: the same details as online. Tags the phone already knows about are checked straight away. A new animal
  can be treated and moved before it has synced.

What you save shows straight away, marked **Waiting to sync**: the new paddock, the withholding warning, or the new animal.

## Syncing

A **"N waiting to sync"** banner shows on the Offline herd page and in the full app while anything hasn't been sent.

Entries are sent **automatically while Farmsley is open with signal**: when it opens, when signal returns, when you come
back to the app, when you save something, and every minute while anything is waiting. Tap the banner to see the list,
where **Sync now** sends them straight away.

- An entry stays on the phone until Farmsley confirms it has it. If signal drops halfway, it's sent again later, and
  Farmsley can tell it's the same entry, so nothing is saved twice.
- **Moves recorded late don't undo newer ones.** If someone moved the same animal later that day from another phone or
  computer, your move goes into the animal's history only, and the newer move decides where it is now.
- If your 14-day login runs out, entries wait. They sync after you log in again.

Until they sync, entries are **only on that phone**. If the phone is lost or reset, they're gone.

## Needs attention

If Farmsley can't save an entry, it stays on the phone under **Needs attention** (tap the banner), with the reason. For
example:

- a new animal with a tag someone else has used since
- a move into a paddock that has since been deleted
- a new animal added before origins were recorded, which needs an origin chosen

Tap **Edit** to fix it, or **Delete** to throw it away. Fixing a new animal lets its waiting treatments and moves through
too. Deleting a new animal also deletes what was recorded for it, and asks first. Refused entries are tried again at each
sync, in case the problem has been fixed in Farmsley.

Entries still waiting can be edited or deleted too, until they've synced. After a sync that was cut off, **Edit** is
hidden until the next sync, because Farmsley may already have them.

## Good to know

- **Farmsley has to be open to sync.** Phones don't sync web apps in the background. Open it when you're back in signal.
- **Logging out deletes the phone's copy and anything not synced yet.** It warns first if anything is waiting. A login that
  simply runs out keeps both.
- **Anyone who can unlock the phone can read the herd copy** until you log out.
- **A new animal's dam and sire must already be in Farmsley**, not another animal still waiting on the phone.
- **Animals saved in Farmsley can't be deleted.** When testing, delete test animals on the phone before they sync.
- **Logging in with a passkey only lasts until the app is closed**, even with Remember me ticked. Log in with your
  password on phones used offline.
- **The free server sleeps when nobody uses it.** The first visit can take about 30 seconds. With weak signal, the phone
  shows the Offline herd page if a page hasn't loaded after 45 seconds.

## Something's not right

| What you see | What to do |
|---|---|
| The browser's "no internet" page instead of the Offline herd | This phone hasn't saved Farmsley yet. Open it once with signal, logged in. On iPhone, do it in the installed app. |
| "You're logged out" on the Offline herd page | Open the full app with signal and log in. Waiting entries sync after that. |
| "Copy from" is days old | Open Farmsley with signal and wait for the dashboard. |
| "Can't reach Farmsley right now" with good signal | The server may be waking up, or having trouble. Wait a minute. Entries are safe on the phone. |
| "This phone couldn't save a new copy" | The phone may be out of space. Free some up and open Farmsley again. |
| An entry is stuck under Needs attention | Read the reason, then Edit or Delete it. |

## How it works

The full app is Blazor Server, which needs a live connection, so the offline page is separate: plain HTML, CSS and
JavaScript in `src/Farmsley.Web/wwwroot/offline`, with no build step.

| File | Job |
|---|---|
| `wwwroot/sw.js` | The service worker. Saves the offline page's files (`SHELL`) and shows `offline/index.html` when a page can't load. It never saves farm pages, `/api`, `/_blazor` or account pages. |
| `offline/index.html`, `offline.css`, `offline.js` | The Offline herd page: lookup, the waiting list and Needs attention. |
| `offline/forms.js` | The treatment, move and new animal forms. |
| `offline/queue.js` | The waiting entries and syncing. |
| `offline/herd-copy.js` | Downloading the herd copy. |
| `offline/database.js` | The phone's storage (IndexedDB, database `farmsley`). |
| `offline/keep-copy.js` | Runs in the full app: keeps the copy fresh, syncs, shows the banner, and clears the phone on logout. |

The server side is `src/Farmsley.Web/Services/Offline`. All endpoints need a login, and return 401 (not the login page)
when logged out:

- `GET /api/offline/herd`: the herd copy. Every animal, plus the paddock, breed and status lists.
- `GET /api/offline/token`: an anti-forgery token. The phone gets a fresh one before each sync.
- `POST /api/offline/sync`: up to 500 new animals, treatments and moves, with the token in the `RequestVerificationToken`
  header. Each entry comes back `accepted`, `duplicate` (already saved) or `rejected` with a reason.

The rules the sync follows:

- It only adds records. The one thing it changes is an animal's current paddock, after a move.
- Each entry has an id made on the phone (`OfflineId`, unique in the database), so sending it twice saves it once.
  Treatments and moves for a new animal point at that animal's `OfflineId`.
- A move changes the animal's current paddock only if it's the animal's latest move by date, then by `RecordedAt`.
- A new animal whose tag is taken is rejected, never merged.

**Changing the offline files:** any change to a file in `SHELL` needs a new `VERSION` in `sw.js`, or phones keep the old
files. `OfflinePageTests` fails and prints the value to use. Phones pick up the new files the next time Farmsley is opened
with signal.

## Testing

### Automated

`dotnet test` covers the offline side in three places, and runs in CI:

- `Services/OfflineHerdTests`, `Services/OfflineSyncTests`: the herd copy and every sync rule.
- `Web/OfflineApiTests`, `Web/OfflinePageTests`, `Web/StaySignedInTests`: logins, the token check, the offline files and
  the `VERSION` check.
- `Web/OfflineBrowserTests`: the offline page in real Chrome with the network switched off. Google Chrome has to be
  installed.

They don't cover a real phone, Safari on iPhone, or the installed app. Use the checklist below for that.

### Flight mode checklist

Run this after a change to the offline page or sync, on each kind of phone you use (iPhone and Android). Use made-up
test animals and **delete them on the phone before turning flight mode off**, because animals saved in Farmsley can't
be deleted.

With signal:

1. Open the installed app, log in with Remember me ticked, and wait for the dashboard.
2. Open **Offline herd** from the menu and check "Copy from" shows just now.

In flight mode:

3. Close the app completely and open it again. The Offline herd page shows, saying there's no signal.
4. Search for a real animal by tag, then by name, and open it. The details and any withholding warning are right.
5. **Add animal** with a made-up tag. It appears in the lookup, marked Waiting to sync.
6. Give the test animal a treatment with withholding days. The warning shows straight away.
7. Move the test animal to another paddock. Its paddock changes straight away.
8. Tap the banner. All three entries are listed under Waiting to sync.
9. **Edit** the treatment and change the dose. The change is kept.
10. **Delete** the test animal. It asks first, then removes the animal and its treatment and move.
11. Check nothing is left waiting: the banner is gone.

To test syncing, record something real that you're happy to keep, such as a treatment that was actually given:

12. In flight mode, record it and close the app.
13. Turn flight mode off and open the app. Within a minute the banner clears.
14. On a computer, check the entry is in Farmsley, once only.

Optional, to test Needs attention: in flight mode, add a new animal with a tag that's already in use but that the phone's
copy doesn't know about yet (added on a computer after the phone's last copy). After syncing it shows under Needs
attention. Delete it there.

### Farm test

Once a release has passed the flight mode checklist, use it for a normal day in the paddocks with patchy signal. Then
check:

- every entry made in the paddock is in Farmsley once, with the right date
- animals are in the right paddocks, especially any moved from two phones
- nothing is left under Waiting to sync or Needs attention
