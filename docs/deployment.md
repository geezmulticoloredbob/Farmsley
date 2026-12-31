# Deployment and rollback

How Farmsley is deployed, and what to do when a deploy goes wrong. The restore steps were rehearsed on the 
live site in December 2026. Run them in PowerShell from the repo folder, signed in with `az login`.

## How it's deployed

- **App:** merging a pull request into `main` runs CI. If the tests pass, the `deploy` job publishes the
  app and deploys it to the `farmsley` web app, then checks `/healthz`. GitHub signs in to Azure with
  OIDC, so there's no stored secret. Watch it under the repo's **Actions** tab.
- **Infrastructure:** `infra/main.bicep`, deployed by hand (see README, Deployment). Only `adminEmail` is
  needed now. Never pass `adminPassword` again: the admin account already exists.
- **Backups:** a zip of `app.db` and the sign-in keys, saved to the `backups` container in storage account
  `farmsleyeicrs4j7s2zn4` every time the app starts (so before every deploy's migrations run) and daily
  at 2am Perth time if the app is awake then. On the Free plan it sleeps when idle, so most backups are
  startup ones. Kept for 30 days.
- **No passwords or master keys:** the storage account's keys and the web app's FTP and deploy passwords
  are switched off. Everything signs in with an Azure identity instead: the app with its own, GitHub with
  OIDC, and you with `az login`. You can list and download backups because the infrastructure deploy gives
  your account read access to the `backups` container.

## Is the site OK?

- https://farmsley.azurewebsites.net/healthz should say `Healthy`.
- The app's own log: in the Azure portal, open the **farmsley** web app, then **Log stream**.

## A deploy broke the app

**Quick fix: put the last good version back.** In GitHub, open **Actions**, then **CI**, and find the last
green run on `main` from before the bad one. Open it and choose **Re-run jobs**, then **Re-run all jobs**.
It redeploys that older commit. GitHub only re-runs runs from the last 30 days.

**Proper fix: undo the change in `main`.** Open the merged pull request on GitHub and press **Revert**.
This opens a new PR that undoes it. Merge it, and CI deploys the reverted code. Do this even after the
quick fix, or the next merge will deploy the bad code again.

## A deploy changed the database and broke it

Going back to older code does **not** undo a database migration. The older code may fail against the
newer database. Restore the backup the app took when the bad version first started: it holds the data
exactly as the old version left it.

1. Put the old code back (quick fix above) and wait for the deploy job to finish.
2. Find the backup. It's the `-startup` backup taken when the bad version was deployed:
   ```powershell
   az storage blob list --account-name farmsleyeicrs4j7s2zn4 --container-name backups --auth-mode login --query "sort_by([], &properties.creationTime)[].{name:name, created:properties.creationTime}" -o table
   ```
3. Restore it with the steps below.

Anything entered after that backup is lost, so check the safety copy (restore step 3) if anyone
entered data since. That includes entries synced from phones: a phone deletes its entries once Farmsley
has them, so it won't send them again. Re-enter them from the safety copy.

## Restore a backup on the server

The site is down for about 3 minutes.

1. **Download the backup** (replace the name with the one you want from the list above):
   ```powershell
   az storage blob download --account-name farmsleyeicrs4j7s2zn4 --container-name backups --auth-mode login --name 2026/12/farmsley-2026-12-16-020000-daily.zip --file backup.zip
   ```
2. **Stop the app**, so nothing writes to the database while it's replaced:
   ```powershell
   az webapp stop --name farmsley --resource-group farmsley-rg
   ```
3. **Sign in to Kudu** (the web app's admin site, which keeps working while the app is stopped) and
   **save a safety copy** of the live data first:
   ```powershell
   $token = az account get-access-token --resource https://management.core.windows.net/ --query accessToken -o tsv
   $kudu = "https://farmsley.scm.azurewebsites.net"
   curl.exe -s -f -H "Authorization: Bearer $token" "$kudu/api/zip/data/" -o safety-copy.zip
   ```
4. **Upload the backup.** Kudu unpacks it into `/home/data`, replacing `app.db` and `keys`:
   ```powershell
   curl.exe -s -f -X PUT -H "Authorization: Bearer $token" --data-binary "@backup.zip" "$kudu/api/zip/data/"
   ```
5. **Check the folder.** `app.db` should now show the backup's time. If an `app.db-journal` file is
   listed, delete it (it belongs to the old database):
   ```powershell
   (Invoke-RestMethod -Uri "$kudu/api/vfs/data/" -Headers @{ Authorization = "Bearer $token" }) | Select-Object name, size, mtime
   curl.exe -s -X DELETE -H "Authorization: Bearer $token" -H "If-Match: *" "$kudu/api/vfs/data/app.db-journal"
   ```
6. **Start the app**, then check `/healthz` says `Healthy` (startup takes 1 to 2 minutes) and log in:
   ```powershell
   az webapp start --name farmsley --resource-group farmsley-rg
   Remove-Variable token
   ```

On startup the app backs up the restored database, so the restore itself is also in the backup list.
Keep `safety-copy.zip` until you're sure the restore is what you wanted.

Phones update their herd copy the next time Farmsley is opened with signal. Entries still waiting on a
phone sync as usual after the restore.

## An infrastructure change broke something

Revert the Bicep change the same way (the **Revert** button on its PR), then deploy the file again:

```powershell
$email = Read-Host "Admin email"
$me = az ad signed-in-user show --query id -o tsv
az deployment group create --resource-group farmsley-rg --template-file infra/main.bicep --parameters adminEmail=$email backupReaderId=$me
```

Deploys only add and update. **Removing a resource from the file does not delete it in Azure.** Delete
it in the portal if it should go. Web app settings are the exception: each deploy replaces all of them
with the ones in the file.