# Getting your data back

Choose **Restore** in the **Job Monitor**, under **Storage** or in the menu of a backup set. The wizard asks four things:

1. **Files.** Expand a job and a backup set, then tick drives, folders or files. Each set shows the files as they were after that run, including those from earlier runs it builds on. A restore uses one set.
2. **Location.** The original location, or a folder of your choice.
3. **Options.** What happens to files that already exist (skipped by default), and whether the folders are recreated. Every file is compared with its checksum. A file that does not match is left out and listed in the log; with the option for corrupt files it is kept next to the original name with the extension `.defekt`.
4. **Name.** With **Submit job on hold** the restore waits at the top of the job monitor until you run it.

The result is in the job history. **Reconfigure** opens the wizard again with the same settings.

File permissions, links and empty folders are not part of a backup. If a catalog was rebuilt with **Inventory**, checksums and deletions are unknown: files deleted between two runs can reappear.

## Restoring from the cloud

ZIPs on a cloud storage can be read in two ways:

- **Staging:** the whole ZIP is downloaded to the staging folder, one at a time, and removed after use. Best if much of it is needed.
- **Directly:** each file is a request of its own. Best for a few files.

**Settings → Restore** sets the threshold: from which share of its content on (by size or by number of files) a ZIP is staged. The default is 25 %. A single file is always read directly. Folders and drives never need staging.

While a restore runs, and later in its log, the diagnosis shows:

| Line | Meaning |
|---|---|
| Bottleneck | What takes most of the time. Orange: something you can change, for example *Threshold too high: lower it to 10 %* |
| Staging | How many ZIPs were downloaded, and whether the threshold fits |
| Share of time | Download, single requests, reading, unpacking, writing (log only) |
| Indicator | The measured values in one line, to pass on |

The verdict applies to this restore. Runs of less than five seconds are not judged.

The indicator `R1 S25>10 Z3+2 G2048/1200 N10-90 V42 L310 T61-14-5-20-9 X48` reads: threshold 25 %, best 10 % · 3 ZIPs downloaded, 2 read directly · on average 2048 MB and 1200 files per ZIP · 10 to 90 % needed · 42 MB/s · 310 ms per request · seconds for download, requests, reading, unpacking, writing · 48 seconds could be saved. `?` means not measured.

# Without the program

The backups are ordinary files and ZIP archives, so you do not need the program to read them.

## Where the files are

```
<storage>\<job folder>\<date>_<time>_<type>\
```

The job folder also holds `c2zipzip-catalog.db`, a copy of the catalog. To find out which set holds a file, double-click the storage and open **Contents**.

## Plain copies (compression off)

Copy the files back with Explorer. The path below the run folder mirrors the original one: `D:\Data\a.txt` is stored as `D\Data\a.txt`.

## ZIP backups

Open the ZIP files with Explorer or a tool such as 7-Zip. A run may consist of several files (`…_001.zip`, `…_002.zip`); extract all of them.

**To get the latest state back:**

1. Extract all ZIPs of the newest **full** backup into an empty folder.
2. Extract each later **incremental** backup of that full backup, oldest first, and overwrite existing files.

Files that you deleted between these runs reappear this way.

## Very large files

A file that is too big for one ZIP is split into `name.001`, `name.002`, … Extract all parts into one folder and join them in a command prompt (`cmd`):

```
copy /b "name.iso.001"+"name.iso.002" "name.iso"
```

## Check your backups

Try a restore now and then.
