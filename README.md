<p align="center">
  <img src="assets/banner.jpg" width="100%" alt="Ignite — Windows boot notifier">
</p>

<p align="center">
  <strong>Know when your PC is ready.</strong><br>
  Ignite shows how long Windows took to start and how much of that time went to startup apps.
</p>

<p align="center">
  <a href="https://github.com/NeTriXoN-BoT/ignite/releases/latest/download/Ignite-Windows.zip"><img src="assets/download-en.svg" width="316" alt="Download Ignite for Windows (ZIP)"></a><br>
  Windows 10 (1803+) and Windows 11 · No admin rights needed<br>
  <a href="https://github.com/NeTriXoN-BoT/ignite/releases/latest">Release notes</a> · <a href="docs/README.de.md">Deutsch</a>
</p>

<p align="center">
  <img src="assets/screenshots/ready-en.png" width="540" alt="Sample boot of 64.4 seconds, including 26.2 seconds in firmware, 24.3 seconds starting Windows and 13.9 seconds loading the desktop and apps">
</p>

## Get started

1. Download the [Windows ZIP](https://github.com/NeTriXoN-BoT/ignite/releases/latest/download/Ignite-Windows.zip), extract the whole folder and run **`Install.cmd`**.
2. Open **Ignite** from Start to try the card. You'll see sample data until the first measurement.
3. Restart and sign in. When startup activity settles, Ignite shows the result in the corner of your screen.

Ignite is unsigned. Windows Smart App Control may block it.

## Read the card

The ring shows where the time went. In the example above, the desktop and startup apps took **13.9 seconds** out of a **64.4-second** boot. Select **Startup apps** to review what launches at sign-in, then compare the next boot with this one.

| Stage | What Ignite measures |
| --- | --- |
| Firmware (BIOS) | Power-on to the start of the Windows boot manager, when the PC reports it. |
| Windows start | The Windows loader and kernel through sign-in. Ignite subtracts time spent waiting for a password, PIN or BitLocker prompt when Windows reports it. |
| Desktop + startup apps | Sign-in until Explorer has launched your startup apps and the PC settles. |

The card compares your result with up to 10 earlier completed boots. It also shows the change since your last boot, your best and average times, and a graph of the last 12 starts.

<details>
<summary><strong>How does Ignite decide when Windows is ready?</strong></summary>

Only the first sign-in after a boot counts. Ignite looks for Explorer's startup events for the current user, then checks CPU load, drive activity and newly started processes every half second.

By default, Ignite looks for five quiet seconds. Average CPU usage must stay at or below 8% or the equivalent of 0.75 logical cores, whichever is higher. The Windows drive must average at most 40% busy. A CPU spike or a burst of new processes restarts the check.

Ignite records the **start** of the quiet period, so the five seconds spent confirming it don't inflate the result. If the PC stays busy for five minutes after sign-in, an amber **Still busy** card appears without a chime.

On systems without full Explorer or drive data, Ignite uses fallback signals and a stricter check. See [the measurement details](docs/technical.md) for event IDs, thresholds and test commands.

</details>

## Make it yours

Right-click the card or choose **…** to pick a corner, switch between English and German, or choose from 11 themes including your Windows accent color. You can also enable a three-note chime, exclude firmware time or keep the card open.

- **Away from your desk?** The card waits for keyboard or mouse input before starting its 15-second countdown. Hover to pause it or click to dismiss.
- **Missed the card?** Open **Ignite** from Start to see the last measurement. Ignite stays out of the way of full-screen games and videos.

<details>
<summary>Show the settings panel</summary>

<p align="center">
  <img src="assets/screenshots/settings-en.png" width="320" alt="Ignite settings with theme, position, language, chime, BIOS time and display options">
</p>

</details>

## Local data and removal

Ignite runs from a scheduled task for your Windows account. Your last 250 boots and preferences stay on your PC in `%LOCALAPPDATA%\Ignite Boot Notifier`. Choose **Open history and settings folder** to view `history.csv` and `settings.ini`.

Uninstall **Ignite Boot Notifier** under **Settings → Apps** to remove the program and its data. To keep your history and preferences, run `Uninstall.cmd -KeepData` from the extracted folder instead.

## Development

[Build and test Ignite](docs/technical.md#build-from-source) with the .NET SDK on Windows.

I maintain Ignite myself. I don’t accept outside contributions, bug reports or feature requests.
