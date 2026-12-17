# How Ignite measures a boot

[Back to Ignite](../README.md) · [Deutsch](README.de.md)

## Timing

The installer puts Ignite in `%LOCALAPPDATA%\Programs\Ignite Boot Notifier`. A scheduled task named `Ignite Boot Notifier (<user SID>)` runs `Ignite.exe --boot` at sign-in for that Windows account. The Start menu shortcut uses `--last` to show the most recent result.

[BootInfo.cs](../src/BootInfo.cs) reads Windows event logs and the registry. It uses Kernel-General event 12 for kernel start and Kernel-Boot event 27 to account for Fast Startup. Kernel-Boot event 30 provides firmware and loader times on supported machines. If firmware time is unavailable, Ignite checks `FwPOSTTime` in the registry and hides the firmware segment if neither source reports it.

When available, Kernel-Boot event 32 supplies BitLocker input time. Ignite estimates the wait at the sign-in screen from LogonUI and Winlogon events. If it cannot identify that wait, it leaves the elapsed time in the result. Subsequent sign-ins during the same boot do not create new measurements.

## Desktop readiness

[ReadyWatcher.cs](../src/ReadyWatcher.cs) looks for the current user's sign-in events in `Microsoft-Windows-Shell-Core/Operational`.

1. **Startup apps.** Explorer reports the `Finalize` or `DesktopStartupApps` step in event 9649. When those events are missing, Ignite can use Run-key events 9705 and 9706. If Explorer provides no signal, Ignite waits for the taskbar and uses a stricter activity check.
2. **System activity.** Ignite samples CPU usage, drive activity and new processes every 500 ms. At the default settings, ten consecutive samples must average at most 8% CPU or 0.75 logical cores, whichever is higher, and at most 40% drive activity. At most three new processes can start in those five seconds. A separate limit rejects short CPU spikes.
3. **Result.** The start of the first qualifying interval is the ready time. If the Windows drive counter is unavailable or Ignite has to rely on activity alone, it requires at least eight seconds and allows at most one new process. After the timeout, it shows **Still busy** and skips the chime.

## Local files

Open **… → Open history and settings folder** to find `%LOCALAPPDATA%\Ignite Boot Notifier`. The app stores up to 250 measurements in a semicolon-delimited `history.csv`. It writes `crash.txt` only if an unhandled exception occurs.

The card edits most preferences in `settings.ini`. Close the card before changing the file manually. The next launch reads the new values.

| Setting | Default | Meaning |
| --- | --- | --- |
| `cpu` | `auto` | Average CPU limit in percent, or the automatic limit described above. |
| `disk` | `40` | Average drive activity limit in percent. Set to `100` to skip this check. |
| `calm` | `5` | Seconds of low activity needed to confirm readiness. |
| `maxwait` | `300` | Seconds to wait after sign-in before showing **Still busy**. |
| `seconds` | `15` | How long to display the card once you're at the PC. |

## Build from source

On Windows, install a recent .NET SDK. The app uses WPF and targets .NET Framework 4.7.2. Run this from the repository root in PowerShell.

```powershell
.\build.ps1
```

The build produces `bin\Release\Ignite.exe` and `dist\Ignite-<version>.zip`. GitHub Releases uses the stable filename `Ignite-Windows.zip` for the same archive. The icon is checked in. To redraw it, run `python tools\make_icon.py` with Pillow installed.

## Try a sample

These commands run without installing a sign-in task. Screenshots use sample data unless you pass `--real`.

```powershell
.\bin\Release\Ignite.exe --demo --lang en
.\bin\Release\Ignite.exe --snapshot preview.png --lang de --theme azure
.\bin\Release\Ignite.exe --snapshot themes.png --themes
```

| Switch | Behavior |
| --- | --- |
| `--variant first`, `best`, `slower` or `busy` | Select a sample for `--demo` or `--snapshot`. |
| `--simulate --trace trace.log` | Run the readiness check as if you just signed in and log each sample. No measurement is appended to history. |
| `--away` | Simulate an empty desk. Create `%TEMP%\ignite-test-back.flag` to signal your return. |
| `--info boot-info.log` | Write timing and signal diagnostics for this PC. |
| `--lang en` or `--lang de` | Choose the language for this run. |
