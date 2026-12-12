# doorbell-kit

Your Electron tray tool waits for one hotkey all day and keeps 300 MB resident for it.
doorbell-kit splits it in two:

```
 doorbell (C#, ~25 MB, always on)          Electron app (off most of the time)
 hotkey -> the instant part -> done
                 |
                 +-- needs more --> App.exe --doorbell=<encoded cmd> -> does it, quits after 10 idle minutes
```

Measured on DuckShot (screenshot tool): resident 307 MB -> 24 MB, hotkey to overlay ~1 s -> 63-86 ms.

## What is in here

| Path | What |
|---|---|
| `dotnet/Doorbell.Core` | hotkeys from Electron accelerator strings, settings.json watcher (keeps the last good copy), `Waker` (wake / queue / flush), single instance + `--ping`, self-restart, start with Windows |
| `dotnet/Doorbell.Region` | freeze the screen under the cursor + full-screen select overlay (handles, size label, six-button toolbar) |
| `electron/doorbell.js` | zero-dependency Electron side: `parseCommand`, `isDoorbellRunning`, `startDoorbell`, `createIdleQuitter` |
| `template/` | smallest doorbell to copy |
| `SKILL.md` | how to wire it and the traps |

Windows only. Target `net48` (ships with Windows); build with the .NET 8 SDK.

```
npm test        # node tests + dotnet test
```
