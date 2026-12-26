# Settings

![Settings](images/settings.png)

| Setting | Meaning |
|---|---|
| Language | Automatic, German or English |
| Theme | Dark or light |
| Naming scheme | Folder name of each run. Placeholders: `{Job}`, `{Type}` (full/incremental), `{Date}`, `{Time}`, `{No}` (number) |
| Folder separator | Replaces characters such as `:` and `\` in job folder names |
| Wait for a disconnected storage | How long a backup waits for its storage to come back; `0` = it fails at once |
| Continue a broken-off backup | See [Backup jobs](Backup-Jobs#interruptions) |
| Restore: staging and threshold | See [Restoring from the cloud](Getting-Your-Data-Back#restoring-from-the-cloud) |
| Folders | Where settings, catalog, logs, settings backups, default backups and staged ZIPs are kept. Without a drive letter they count from the program folder. |
| Connect to rcloneWinLE | See [Cloud backup](Cloud-Backup-with-rcloneWinLE) |
| Overdue backups | Jobs turn red after this many days; `0` switches it off |

## Back up the settings

Program menu → **Back up settings…** writes one ZIP with settings, jobs, history, upload status, catalogs and logs. **Restore settings…** reads it back; the current state is saved first, then the program restarts.

This ZIP does **not** contain your backed up files.
