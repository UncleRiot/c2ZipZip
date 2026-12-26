# c² ZipZip - Backup & Recovery

Portable backup for Windows (.NET 10, WPF): ZIP backups or a plain mirror to local drives, NAS, USB and mounted cloud drives.

![Job monitor](docs/screenshots/job-monitor.png)

## What it does

- **Full and incremental backups** into ZIP files (maximum size selectable) or uncompressed copies
- **Mirror** with plain files and a folder for older versions; nothing is deleted at the target
- **Restore wizard** for single files or whole sets, checked against checksums
- **Verify** of existing backups
- **Retention** by age; sets can be kept and commented, the newest backup is protected
- **Selection** by folder tree, exclusion patterns and reusable selection lists
- **HTML log** for every run and a history for each job
- **Cloud upload status** with [rcloneWinLE](https://github.com/UncleRiot/rcloneWinLE) 0.7.24.0 or later (optional)
- German and English, dark and light, settings stored next to the program

| Restore | Log |
|---|---|
| ![Restore wizard](docs/screenshots/restore.png) | ![Log of a run](docs/screenshots/log.png) |

The screenshots show the German user interface with sample data.

## Not included yet

- Scheduled runs: backups are started by hand
- File permissions, links and empty folders
- Files locked by other programs (no VSS)

## Build

Requires Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet build c2ZipZip.slnx -c Release
```

The project is in development. Keep a second backup of important data until you have checked your restores.

More in the [documentation](docs/wiki/Home.md).

**Author:** Daniel Capilla (UncleRiot)
