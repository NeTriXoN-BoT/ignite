IGNITE  |  Windows boot notifier
Windows 10 version 1803 or later and Windows 11

GET STARTED

1. Extract the entire ZIP and run Install.cmd from the extracted folder.
   Ignite installs for your account without administrator rights.
   The executable is unsigned. Windows may block it on some systems.
2. Open Ignite from Start to see a sample until your first measured boot.
3. Restart and sign in. The card appears when startup activity settles.
   If your PC is still busy after five minutes, the card shows an amber
   status and skips the chime.

USING THE CARD

Right-click the card or choose the three dots to change the theme,
corner, chime or how long the card stays visible. Hover to pause
the countdown. Click the card to close it. Open Ignite from Start to
review the last boot. Choose Startup apps to open Windows settings.

FILES AND REMOVAL

Program        %LOCALAPPDATA%\Programs\Ignite Boot Notifier
Local data     %LOCALAPPDATA%\Ignite Boot Notifier
               history.csv, settings.ini and crash.txt if a crash occurs

A scheduled task runs Ignite at sign-in. Only the first sign-in after a
boot is measured. To remove Ignite and its data, uninstall Ignite Boot
Notifier in Settings > Apps. To keep your history and preferences, run
Uninstall.cmd -KeepData from the extracted folder instead.

https://github.com/NeTriXoN-BoT/ignite/releases/latest
