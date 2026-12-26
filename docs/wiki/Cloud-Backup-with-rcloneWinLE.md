# Cloud backup with rcloneWinLE and c2ZipZip

[rcloneWinLE](https://github.com/UncleRiot/rcloneWinLE) mounts OneDrive as a drive. c2ZipZip backs up to that drive and shows what still has to be uploaded.

## 1. Mount the cloud drive

1. Install [WinFsp](https://winfsp.dev/rel/) and start rcloneWinLE (it can download rclone for you).
2. Under **Accounts**, sign in or import an existing `rclone.conf`.
3. Under **Drives**, add a mapping and choose **Connect**.

Keep the write cache of the mapping switched on. Without it, interrupted uploads are not resumed.

## 2. Create the storage

In c2ZipZip add a [storage](Storage) of type **Cloud** and choose the mounted drive letter.

## 3. Connect the two programs

In c2ZipZip open **Settings** and tick **Connect to rcloneWinLE** (rcloneWinLE 0.7.24.0 or later). The connection is local and read-only.

## 4. Run a backup

A backup is finished when the files are written to the drive. **The upload may take much longer.**

- The job row shows the upload, for example *uploading – 67 %*
- Expand the job to see the separate **Upload** row
- Double-click that row for the open files and a log

![Upload window](images/upload-window.png)

When everything is uploaded, the HTML log gets an *Upload* section and the job history an upload entry. A job turns red if files are missing at the target.

Interruptions and continuations are recorded with time, percent and amount, in the live log and in the *Upload* section.

## Good to know

- Keep rcloneWinLE running and the computer on until the upload has finished.
- You may close c2ZipZip: rclone keeps uploading, and the status is picked up at the next start.
- **time unknown** means the rclone log no longer has the entry.
- Removing an upload entry does not stop rclone.
