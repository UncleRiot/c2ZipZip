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

`Ctrl+V` pastes several lines as exclusions.

## Selection lists

A selection list stores folders and exclusions under a name, independent of any job. Manage them in the program menu under **Selection lists**: create, edit, copy, delete, or start **From job…** with the selection of an existing job. **Save as selection list…** in the selection window does the same for the job you are editing.

In a job, **Selection lists…** adds one or more lists. Their content is copied, so later changes to a list do not change the job.

- Exclusion patterns such as `*.tmp` or `*\bin\` count for all folders of the job. A message names those that also affect folders of another list. To exclude something in one place only, use the full path.
- A folder that one list selects and another leaves out is backed up.
- A list without folders counts for the whole job.

### Find and tidy up entries

The **Filter** above *Selection Details* shows only matching entries. Marking and deleting only affects what is shown.

Up to version 0.4.55, adding several lists wrote every pattern out for every folder. **Condense…** turns these entries back into single patterns and shows them first. In a job it also removes exclusions that have no effect because their folder is not selected.

### Text files

**Export…** and **Import…** write and read a selection as plain text, one entry per line. Lines without a heading are exclusions:

```
[Include]
C:\Folder\XYZ

[Exclude]
C:\Folder\Other
*\bin\
*.tmp
```

In *Selection Details* an import adds the entries that are not there yet; in the overview it creates a new selection list.

## Backup settings

**Edit** below *Backup* opens the options.

![Backup options](images/backup-options.png)

- **Storage** of the job
- **Count sources first**: needed for percent and remaining time
- **Keep for**: how long full and incremental backups are kept
- **New full backup after**: a number of days since the last full backup, or a number of incremental backups; `0` = off
- **Compression**: *Fast*, *Normal* or *Maximum* write ZIP files; **Off** writes a plain 1:1 copy. Files that do not get smaller, such as videos, pictures and archives, are detected and stored in the ZIP as they are, which is much faster

## Full and incremental

- A **full** backup saves everything selected.
- An **incremental** backup saves what is new or changed since the last run of the same chain.

An incremental run becomes a full one if there is no usable full backup or the catalog had to be rebuilt. If you selected more since the last full backup, a full backup is run as well; when you start the incremental row by hand, you are asked first.

The same happens when a limit under **New full backup after** is reached, whichever comes first. Without a limit no new full backup is made on its own, so the chain keeps growing and its space is never freed. The limits are checked when a backup starts; they do not start one.

## Interruptions

If the storage goes away during a backup, the run waits for it, by default up to 5 minutes. When the same storage is back, only the ZIP that was being written is done again. The run then ends **with warnings**, and the log names the time and duration.

A backup that broke off or was canceled is continued by the next run in the same folder. Finished ZIPs stay, and only missing or changed files are saved. A file that spans several ZIPs starts from its beginning if it was not finished. Until the backup is complete it counts as incomplete. The progress counts the whole backup; **Taken over** in the live window shows what was already there.

Both can be changed in the [Settings](Settings) under **Backup**.

## Retention

Old backups are removed after a successful run. A full backup and its incrementals form a **chain**, and a chain is only removed when all of its sets have expired. The newest complete chain is never removed automatically. Only files listed in the catalog are deleted.

## More

- **Copy job** duplicates a job with all settings
- **Delete** removes the job, not its backups
- A job turns **red** when its last backup is too old, see [Settings](Settings)
- While a job runs, double-click its entry in **Job Histories** for the live window
