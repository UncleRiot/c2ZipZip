# Backup jobs

A job has sources, one storage, and separate settings for full and incremental backups.

![Job window](images/backup-job.png)

## Choose the sources

**Edit** below *Sources* opens the selection. In **Browse** you tick drives, folders and files; the space bar toggles the current entry. **Selection Details** lists the resulting rules.

![Selection details](images/selection-details.png)

Exclusions can be names or patterns, one per line:

| Rule | Meaning |
|---|---|
| `*.tmp` | files or folders with this name at any depth |
| `*\bin\` | folders named `bin` at any depth |
| `\Claude\cache\` | counted from the selected source folder |
| trailing `\` | folders only |

`Ctrl+V` pastes several lines as exclusions. **Save as profile…** stores a rule list; **Add profiles…** copies it into another job.

## Backup settings

**Edit** below *Backup* opens the options.

![Backup options](images/backup-options.png)

- **Storage** of the job
- **Count sources first**: needed for percent and remaining time
- **Keep for**: how long full and incremental backups are kept
- **Compression**: *Fast*, *Normal* or *Maximum* write ZIP files; **Off** writes a plain 1:1 copy

## Full and incremental

- A **full** backup saves everything selected.
- An **incremental** backup saves what is new or changed since the last run of the same chain.

An incremental run becomes a full one if there is no usable full backup or the catalog had to be rebuilt. If you selected more since the last full backup, a full backup is run as well; when you start the incremental row by hand, you are asked first.

## Retention

Old backups are removed after a successful run. A full backup and its incrementals form a **chain**, and a chain is only removed when all of its sets have expired. The newest complete chain is never removed automatically. Only files listed in the catalog are deleted.

## More

- **Copy job** duplicates a job with all settings
- **Delete** removes the job, not its backups
- A job turns **red** when its last backup is too old, see [Settings](Settings)
- While a job runs, double-click its entry in **Job Histories** for the live window
