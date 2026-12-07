# PharmaFlow

Windows pharmacy POS and inventory app (WPF + SQLite).

## Google Drive Backup Setup

PharmaFlow backs up the local SQLite database directly to the user's Google Drive. No backend server is required.

1. Open [Google Cloud Console](https://console.cloud.google.com/)
2. Create a project (or select an existing one)
3. Enable the **Google Drive API**
4. Configure the OAuth consent screen (External is fine for personal/testing use)
5. Create credentials → **OAuth client ID** → Application type: **Desktop app**
6. Download the JSON file and save it as:

   ```
   PharmaFlow.Wpf/google_credentials.json
   ```

7. Build PharmaFlow.Wpf — the credentials file is embedded as a resource

### Scope

The app requests `drive.file` only. It can see and manage files **it created** (PharmaFlow backups), not the rest of the user's Drive.

### In-app usage

1. Open **Settings** → **Google Drive Backup**
2. Click **Connect Google** and complete the browser sign-in
3. Use **Backup Now** / **Restore from Drive**, or rely on automatic backup at 23:30 and on exit (if the last backup is older than 12 hours)




I’ll check the app’s firewall rule name and then give you the shortest Windows steps, including a command you can run as Administrator if the automatic rule was not created.

Read , lines 250 to 273

Read , lines 220 to 270

**Option 1: Windows Settings**

1. Press `Win + R`, type:
   ```text
   wf.msc
   ```
2. Select **Inbound Rules**.
3. Click **New Rule…**
4. Choose **Port** → **TCP**.
5. Specific local port:
   ```text
   5051
   ```
6. Choose **Allow the connection**.
7. Select **Private** network.
8. Name it:
   ```text
   PharmaFlow Scanner WebSocket
   ```
9. Restart PharmaFlow.Wpf.

**Option 2: Administrator command**

Open **PowerShell as Administrator** and run:

```powershell
netsh advfirewall firewall add rule name="PharmaFlow Scanner WebSocket" dir=in action=allow protocol=TCP localport=5051 profile=any
```

Then restart the desktop app and connect the phone to:

```text
IP: 192.168.1.3
Port: 5051
```

The app tries to create this rule automatically, but Windows may reject it without administrator permission (`WebSocketServerService.cs:223`).