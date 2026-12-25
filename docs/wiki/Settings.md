# Settings

![Settings](images/settings.png)

| Setting | Meaning |
|---|---|
| Language | Automatic, German or English |
| Theme | Dark or light |
| Naming scheme | Folder name of each run. Placeholders: `{Auftrag}` (job), `{Typ}` (full/incremental), `{Datum}` (date), `{Zeit}` (time), `{Nr}` (number) |
| Folder separator | Replaces characters such as `:` and `\` in job folder names |
| Folders | Where settings, catalog, logs, settings backups and default backups are kept. Without a drive letter they count from the program folder. |
| Connect to rcloneWinLE | See [Cloud backup](Cloud-Backup-with-rcloneWinLE) |
| Overdue backups | Jobs turn red after this many days; `0` switches it off |

## Back up the settings

Program menu → **Back up settings…** writes one ZIP with settings, jobs, history, upload status, catalogs and logs. **Restore settings…** reads it back; the current state is saved first, then the program restarts.

This ZIP does **not** contain your backed up files.
