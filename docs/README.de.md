<p align="center">
  <img src="../assets/banner.jpg" width="100%" alt="Ignite — Startzeit von Windows messen">
</p>

<p align="center">
  <strong>Wann ist dein PC einsatzbereit?</strong><br>
  Ignite zeigt dir nach der Anmeldung, wie lange der Start gedauert hat und wie viel Zeit davon auf die Autostart-Apps entfällt.
</p>

<p align="center">
  <a href="https://github.com/NeTriXoN-BoT/ignite/releases/latest/download/Ignite-Windows.zip"><img src="../assets/download-de.svg" width="316" alt="Ignite für Windows herunterladen (ZIP)"></a><br>
  Windows 10 (ab Version 1803) und Windows 11 · Keine Adminrechte nötig<br>
  <a href="https://github.com/NeTriXoN-BoT/ignite/releases/latest">Aktuelle Version</a> · <a href="../README.md">English</a>
</p>

<p align="center">
  <img src="../assets/screenshots/ready-de.png" width="540" alt="Beispiel mit 64,4 Sekunden Startzeit, davon 26,2 Sekunden für das BIOS, 24,3 für Windows und 13,9 für Desktop und Autostart-Apps">
</p>

## Installation

1. Lade die [ZIP-Datei für Windows](https://github.com/NeTriXoN-BoT/ignite/releases/latest/download/Ignite-Windows.zip) herunter, entpacke sie vollständig und starte **`Install.cmd`**.
2. Öffne **Ignite** im Startmenü. Bis zur ersten Messung siehst du eine Vorschau mit Beispieldaten.
3. Starte den PC neu und melde dich an. Sobald die Startaktivität nachlässt, erscheint die Karte in einer Bildschirmecke.

Ignite ist nicht digital signiert. Smart App Control kann den Start unter Windows blockieren.

## Was bedeutet die Startzeit?

Im Beispiel oben brauchten der Desktop und die Autostart-Apps **13,9 von 64,4 Sekunden**. Über **Autostart-Apps** kannst du prüfen, welche Programme Windows bei der Anmeldung startet. Nach einem Neustart siehst du, wie sich Änderungen ausgewirkt haben.

| Abschnitt | Messung |
| --- | --- |
| Firmware (BIOS) | Vom Einschalten bis zum Start des Windows-Bootmanagers, sofern dein PC die Dauer meldet. |
| Windows-Start | Vom Laden von Windows bis zur Anmeldung. Wartezeiten bei der Anmeldung und der BitLocker-PIN zieht Ignite ab, wenn Windows diese Zeiten meldet. |
| Desktop + Autostart-Apps | Von der Anmeldung bis zu dem Zeitpunkt, an dem die Autostart-Apps gestartet sind und die Auslastung sinkt. |

Ignite vergleicht den Start mit bis zu zehn früheren abgeschlossenen Starts. Die Karte zeigt außerdem die Änderung zum letzten Start, die Bestzeit, den Durchschnitt und den Verlauf der letzten zwölf Starts.

<details>
<summary><strong>Wann gilt der PC als bereit?</strong></summary>

Ignite misst nur die erste Anmeldung nach dem Systemstart. Sobald der Explorer die Autostart-Apps gestartet hat, prüft Ignite, ob Prozessor und Laufwerk fünf Sekunden lang wenig ausgelastet sind und kaum neue Prozesse starten.

Für die Messung zählt der Beginn dieser Ruhephase. Die fünf Sekunden zur Bestätigung kommen also nicht zur Startzeit hinzu. Wenn Windows zu wenige Messwerte liefert, wartet Ignite länger. Bleibt der Rechner nach der Anmeldung fünf Minuten lang ausgelastet, erscheint die gelbe Meldung **Noch beschäftigt** ohne Signalton.

</details>

## Einstellungen

Klicke mit der rechten Maustaste auf die Karte oder wähle **…**. Hier kannst du die Bildschirmecke, die Sprache und eines von elf Farbschemata auswählen. Auch die Windows-Akzentfarbe steht zur Wahl. Du kannst einen Signalton einschalten, die BIOS-Zeit ausblenden oder die Karte offen lassen.

- **Noch nicht am Platz?** Die Karte wartet auf eine Maus- oder Tastatureingabe. Danach bleibt sie 15 Sekunden sichtbar. Solange der Mauszeiger über der Karte liegt, pausiert der Countdown.
- **Karte verpasst?** Öffne **Ignite** im Startmenü, um die letzte Messung anzusehen. Bei Spielen und Videos im Vollbild verschwindet die Karte.

<details>
<summary>Einstellungen anzeigen</summary>

<p align="center">
  <img src="../assets/screenshots/settings-de.png" width="320" alt="Einstellungen für Farbe, Position, Sprache, Ton, BIOS-Zeit und Anzeigedauer">
</p>

</details>

## Daten und Deinstallation

Eine geplante Aufgabe startet Ignite bei der Anmeldung mit deinem Windows-Konto. Die letzten 250 Messungen und deine Einstellungen bleiben auf deinem PC. Über **Ordner mit Verlauf und Einstellungen öffnen** findest du `history.csv` und `settings.ini` unter `%LOCALAPPDATA%\Ignite Boot Notifier`.

Unter **Einstellungen → Apps** entfernst du **Ignite Boot Notifier** samt Daten. Möchtest du Verlauf und Einstellungen behalten, führe stattdessen `Uninstall.cmd -KeepData` im entpackten Ordner aus.

## Entwicklung

[Anleitung zum Kompilieren und Testen](technical.md#build-from-source) (Englisch)

Ich entwickle und pflege Ignite allein. Ich nehme keine externen Beiträge, Fehlermeldungen oder Funktionswünsche an.
