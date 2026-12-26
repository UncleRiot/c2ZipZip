# c² ZipZip - Backup & Recovery

A small, portable Windows backup application built with .NET 10 and WPF: full and incremental backups into ZIP files or plain copies, organised as jobs and storages. Local drives, folders and mounted cloud drives work as targets.

![Job monitor with jobs, running upload and job history](docs/screenshots/job-monitor.png)

## Features

**Backup jobs**
- Full and incremental backups, started by hand
- Folder tree with check boxes, plus exclusions by name or pattern (`*.tmp`, `*\bin\`, `\cache\`); selection lists store folders and exclusions as templates, and a job can take over several of them
- ZIP files with a maximum size, or uncompressed 1:1 copies in a dated folder
- Separate retention for full and incremental backups
- Copy a job with all its settings
- A job turns red when its last backup is older than a configurable number of days

![Backup job with sources and backup settings](docs/screenshots/backup-job.png)

**Logs and warnings**
- One HTML log per run; similar messages are grouped and can be folded out
- Warnings can be ignored per job: files held open by other programs, own folders and patterns, or directly from the log

| Log | Ignore warnings |
|---|---|
| ![HTML log of a run](docs/screenshots/log.png) | ![Dialog to ignore warnings](docs/screenshots/ignore-warnings.png) |

**Storage and catalog**
- One SQLite catalog per job, kept locally and copied to the target
- The catalog can be rebuilt from the target ("Inventory")
- Backup sets with their contents; expired sets can be removed by hand

**Restore**
- A wizard brings back files and folders of any backup set, to the original or a different location
- Every file is compared with its checksum before it takes its place; existing files are skipped unless you choose otherwise
- ZIPs from the cloud are downloaded first if enough of them is needed; a short diagnosis names the bottleneck and the threshold that fits
- "Backup & Restore" shows a calendar with the result of each day and the restores that have run

**Cloud drives with rcloneWinLE** (optional)

If the target is a drive mounted by [rcloneWinLE](https://github.com/UncleRiot/rcloneWinLE) (0.7.24.0 or later), c2ZipZip shows the upload of every run with progress, a live log, a section in the HTML log and a history entry. Turn on the connection in the settings.

**General**
- German and English, dark and light design
- Portable: settings, catalog and logs are stored next to the program by default

## Not included yet

- Scheduled runs
- File permissions, links and empty folders are neither backed up nor restored
- Backup of files that other programs keep locked (no VSS)

## Building

Requires Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet build c2ZipZip.slnx -c Release
```

```powershell
dotnet run --project Tests -c Release
```

The project is in development. Keep a second backup of important data until you have checked your restores.

**Author:** Daniel Capilla (UncleRiot)
