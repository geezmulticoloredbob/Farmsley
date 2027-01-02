# Farmsley

A beef farm management app for the family farm: herd records, paddocks on a satellite map, movements, and
health treatments with meat withholding periods. Built with ASP.NET Core Blazor (.NET 10), EF Core and SQLite,
hosted on Azure App Service and deployed from GitHub Actions.

## Screenshots

All screenshots use made-up demo data.

| Dashboard | Herd |
|---|---|
| ![Dashboard with head count, withholding alerts and recent health records](docs/screenshots/dashboard.png) | ![Herd list with filters and pregnancy badges](docs/screenshots/herd.png) |
| **Paddock map** | **Animal record** |
| ![Satellite map with drawn paddock boundaries, areas and stocking rates](docs/screenshots/paddocks.png) | ![Animal detail with withholding warning, health history and movements](docs/screenshots/animal.png) |

<img src="docs/screenshots/herd-phone.png" alt="Herd list on a phone" width="260">

## Features

- **Herd registry**: tag, name, class (with calf type), pregnancy tick for cows and heifers, breed from an admin-managed list, birth date, origin (purchased or owner bred), optional purchase date for purchased animals, dam/sire, and status from an admin-managed list where each status is flagged on-farm or off-farm
- **Paddocks & movements**: a satellite farm map where each paddock's boundary is drawn and its area worked out, paddock list with headcount and stocking rate, single or bulk moves with full movement history
- **Health & treatments**: vaccinations, drenches, treatments and vet visits for one animal or a whole paddock, with meat withholding periods tracked on the dashboard
- **Admin settings**: choose which cards and lists the dashboard shows and in what order; manage the breeds and statuses lists; on-farm statuses decide which animals count in the dashboard, paddock head counts and health lists
- **Invite-only accounts**: admins add people, choose who else is an admin, and reset passwords from the Users page. Admin pages need a passkey or authenticator app sign-in

## On a phone

Farmsley can be installed to the home screen, where it opens full screen with its own icon. On iPhone, open the site in Safari, tap **Share**, then **Add to Home Screen**. On Android, open it in Chrome and tap **Install app** (or **Add to Home screen** in the menu).

**With no signal** the installed app can still look up the herd and record treatments, moves and new animals, for one animal or a whole paddock. They wait on the phone and sync when Farmsley is open with signal again. Anything Farmsley can't save, such as a new animal with a tag that's taken, is listed under **Needs attention** to fix or delete. Everything else needs signal.

See **[docs/offline.md](docs/offline.md)** for setting up a phone, using it with no signal, what to do when something's not right, how it works, and the flight mode test checklist.

## Running locally

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). There's no public sign-up, so first give yourself an admin account with user secrets (stored outside the repo):

```sh
cd src/Farmsley.Web
dotnet user-secrets set "Seed:Users:0:Email" "you@example.com"
dotnet user-secrets set "Seed:Users:0:Password" "<a password>"
dotnet user-secrets set "Seed:Users:0:Admin" "true"
dotnet run
```

Open http://localhost:5243 and sign in. The SQLite database (`Data/app.db`) is created and migrated automatically on startup.

## Accounts

Accounts listed under `Seed:Users` in configuration are created on startup if they don't exist yet. Admins add everyone else from the **Users** page, which also handles password resets, since no email is sent yet. On the server, the first admin comes from the Bicep (see [Infrastructure](#infrastructure)).

Five wrong passwords in a row lock an account for 15 minutes. Admins see a **locked** badge on the Users page, and setting a new password there unlocks it straight away.

The admin pages (**Users** and **Settings**) only open when an admin logged in with a passkey or an authenticator app code, so a stolen password alone can't change accounts or settings. An admin who logged in with just a password can still use the farm pages, and the admin pages explain how to set one up. Each admin adds a passkey or authenticator under their account settings, then logs out and back in with it. This applies locally too (passkeys work on `localhost`).

- **Remember this machine:** ticking it on the authenticator code screen means later logins on that device skip the code, so they count as password-only and the admin pages stay closed there. Log in with a passkey instead, or leave it unticked.
- **Keep your recovery codes safe, away from your phone.** Once an authenticator app is set up, logging in with a password also asks for a code. If you lose your phone, choose **log in with a recovery code** on the code screen. It opens the admin pages too. Then set up the authenticator again and add a new passkey under your account settings.
- **If you lose your passkey, authenticator and recovery codes all at once**, you can't log in, and another admin can't fix it from the Users page: a new password still asks for a code. Getting back in means editing the database on the server by hand, so keep the recovery codes somewhere safe.

## Tests

```sh
dotnet test
```

The suite in `tests/Farmsley.Tests` runs against throwaway SQLite databases built from the real migrations, so apart from Google Chrome it needs no setup:

- `Domain`, `Services`: withholding periods, class labels, paddock moves, backup and restore archives
- `Data`: migrations apply cleanly and match the model (catches a forgotten migration), data carry-over, account seeding, SQLite journal mode
- `Web`: the real app in memory: who can reach which pages, lockout, `/healthz`, how it starts on Azure, backups on startup, and a backup restored into a fresh app
- `Components`: page behaviour in the browser, rendered with bUnit (forms, buttons, dropdowns)
- `Web/OfflineBrowserTests`: the offline pages in real Chrome with the network switched off, so Google Chrome has to be installed. They don't cover a real phone: see the [flight mode checklist](docs/offline.md#flight-mode-checklist).
- `Web/DocsLinkTests`: every link between the README and the docs points at a file and heading that exist

GitHub Actions runs the build and tests on every pull request and push to `main`, and fails if any package (including ones pulled in by others) has a published security advisory.

## Changing the data model

```sh
dotnet tool restore
cd src/Farmsley.Web
dotnet ef migrations add <Name> -o Data/Migrations
```

Migrations run automatically when the app starts, locally and on the server.

## Deployment

The app runs on Azure App Service (Linux, Free plan, Australia East). **When something goes wrong, see [docs/deployment.md](docs/deployment.md)** for undoing a bad deploy and restoring a backup.

### Automatic deploys

Merging a pull request into `main` runs CI (`.github/workflows/ci.yml`). If the tests pass, the `deploy` job publishes the app, deploys it, and waits for `/healthz` to report healthy. GitHub signs in to Azure with OIDC as a managed identity that may only deploy to this web app, so no password or secret is stored anywhere. Pull requests only run the tests.

### Infrastructure

Everything in Azure is defined in [`infra/main.bicep`](infra/main.bicep):

- **App Service plan**: F1 (Free) Linux. It costs nothing, but the app sleeps after about 20 minutes with no visitors, so the next visit waits around 30 seconds while it starts. It also has 60 CPU minutes a day, 1 GB of storage and 5 live connections. For an always-on app, switch the plan to B1 (about AU$20 a month) and turn `alwaysOn` back on.
- **Web app**: .NET 10, HTTPS only, TLS 1.2, WebSockets (Blazor Server needs them), session affinity, health check on `/healthz`, server clock on Perth time. The SQLite database lives at `/home/data/app.db`, App Service's persistent storage.
- **Backup storage**: a private storage account with a `backups` container. Backups are deleted after 30 days, and the web app writes them with its managed identity.
- **GitHub deploy identity**: trusted only for runs from this repo's `main` branch, with permission to deploy to the web app and nothing else.
- **Budget**: AU$1 a month on the resource group, with an email at 80% actually spent and when the month is forecast to go over. On the Free plan only backup storage costs anything (cents), so an email means something unexpected is costing money. A budget only alerts; it doesn't stop spending.
- **Logs**: the app's console output is kept for 3 days (up to 35 MB). Read it in the portal under the web app's **Log stream**.

The infrastructure is deployed by hand. Preview the changes, then apply them:

```powershell
$me = az ad signed-in-user show --query id -o tsv
az deployment group what-if --resource-group farmsley-rg --template-file infra/main.bicep --parameters adminEmail=<you@example.com> backupReaderId=$me
az deployment group create  --resource-group farmsley-rg --template-file infra/main.bicep --parameters adminEmail=<you@example.com> backupReaderId=$me
```

Each deploy replaces all of the web app's settings with the ones in the file, so change settings there rather than in the portal. The first admin's temporary password is a `@secure()` parameter: pass `adminPassword=...` on the **first** deploy only. On later deploys, leave it out and the setting is removed. The account itself stays. `backupReaderId` gives your own account read access to the backups, which you need because the storage account's keys are switched off.

### Storage on the server

On Azure App Service (detected by its `WEBSITE_SITE_NAME` setting) the app adjusts for `/home` being a network file share:

- **SQLite uses its classic `delete` journal instead of WAL.** WAL relies on shared memory that network shares don't reliably support. Override with `Database:JournalMode` (`delete` or `wal`).
- **Sign-in keys are kept in a `keys` folder next to the database**, so sign-ins survive restarts and redeploys and the keys are backed up with the data. Override with `DataProtection:KeysFolder`.

Running locally, neither applies.

### Backups

A backup is one zip holding `app.db` and the `keys` folder. The database is copied with SQLite's backup API, so the copy is consistent even while people are using the app. Backups are made:

- **every time the app starts**, before migrations run. A deploy restarts the app, so each deploy gets a backup of the data exactly as the previous version left it.
- **every day** at 2am farm time (`Backup:DailyAt` changes it), if the app is running then. On the Free plan the app sleeps when nobody is using it, so most backups are startup ones.

They're saved as `yyyy/MM/farmsley-<date>-<time>-<reason>.zip` to `Backup:ContainerUri`, the Blob Storage container. Alternatively they go to `Backup:Folder`, a folder on disk, which is handy for trying backups locally. With neither set, as when running locally, there are no backups. A failed backup is logged and the app keeps running.

To restore one, follow [docs/deployment.md](docs/deployment.md#restore-a-backup-on-the-server). Locally, stop the app, unzip the backup into the data folder, and delete any `app.db-wal`, `app.db-shm` or `app.db-journal` left there.

### Health check

`GET /healthz` returns `Healthy` (200) when the app is running and can query its database, and `Unhealthy` (503) otherwise. It needs no sign-in and shows no details, so uptime monitors, Azure's health check and the deploy job can use it. (`/health` is the health records page.)

## Layout

- `src/Farmsley.Web/Domain`: entities (Animal, Breed, AnimalStatus, DashboardItemSetting, Paddock, Movement, HealthRecord)
- `src/Farmsley.Web/Data`: EF Core DbContext, migrations, account seeding, SQLite setup
- `src/Farmsley.Web/Services`: herd operations (moves, withholding), the health check, and `Backups`
- `src/Farmsley.Web/Components/Pages`: Blazor pages
- `src/Farmsley.Web/wwwroot/offline`, `wwwroot/sw.js`: the offline herd page, in plain JavaScript, and the service worker that shows it when there's no signal
- `tests/Farmsley.Tests`: automated tests
- `infra`: Azure resources as Bicep
- `docs`: the offline guide, the deployment and rollback guide, and screenshots
- `.github/workflows`: CI and deploy

## Third-party map pieces

- [Leaflet](https://leafletjs.com) 1.9.4 and [Leaflet-Geoman](https://geoman.io) (free edition) 2.17.0 are vendored in `wwwroot/lib` (both MIT licensed).
- Map imagery is loaded live from Esri World Imagery (satellite) and OpenStreetMap (street map), with attribution shown on the map. Only map tiles are fetched; no farm data is sent to them.

## License

Copyright (c) 2026. All rights reserved; see [LICENSE](LICENSE). The vendored libraries in `wwwroot/lib` keep their own MIT licenses.
