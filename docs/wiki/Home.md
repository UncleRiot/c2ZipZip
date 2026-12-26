# c² ZipZip - Backup & Recovery

A small, portable Windows backup application: full and incremental backups into ZIP files or plain copies, organised as **jobs** and **storages**.

![Job monitor](images/job-monitor.png)

## Where to start

1. [Getting started](Getting-Started): build the program and run your first backup
2. [Storage](Storage): where backups go, and what is stored there
3. [Backup jobs](Backup-Jobs): what is backed up, and how
4. [Logs and warnings](Logs-and-Warnings)
5. [Cloud backup with rcloneWinLE](Cloud-Backup-with-rcloneWinLE)
6. [Settings](Settings)
7. [Getting your data back](Getting-Your-Data-Back)

## Good to know before you rely on it

- **File permissions, links and empty folders** are not part of a backup, so a restore does not bring them back, see [Getting your data back](Getting-Your-Data-Back).
- Backups are **started by hand**. Schedules are not available yet.

- Files that another program keeps locked are skipped and listed in the log (no VSS).

Test a restore before you depend on a backup.
