# QuickDock

Ersatz für die Symbolleiste in der Taskleiste von Windows 10, die es in Windows 11 nicht mehr gibt.
QuickDock legt eine schmale Icon-Leiste direkt über die Taskleiste. Maximierte Fenster bleiben
automatisch darüber, genau wie bei einer echten Taskleiste.

Läuft unter Windows 10 und 11 ohne Installation. Es braucht nur das .NET Framework 4.8, das bei Windows dabei ist.

Starten: `QuickDock.exe` doppelklicken. Beim allerersten Start sucht QuickDock den Ordner der bisherigen
Symbolleiste (z. B. `Desktop\Tools`) und übernimmt die Verknüpfungen in derselben Reihenfolge. Deshalb
die alte Symbolleiste erst ausblenden, wenn QuickDock einmal gestartet wurde. Findet sich keine Symbolleiste,
startet die Leiste leer. Später geht das auch über Rechtsklick → Weitere → Ordner importieren.

## Bedienen

| Aktion | Wirkung |
|---|---|
| Klick | Programm / Datei / Ordner / Webseite öffnen |
| Umschalt + Klick | Als Administrator ausführen |
| Strg + Klick | Speicherort im Explorer öffnen |
| Mittlere Maustaste | Öffnen (bei einer Gruppe: alle starten) |
| Rechtsklick | Menü: umbenennen, bearbeiten, entfernen, Gruppe, Trennlinie … |
| Maus kurz über einem Icon | Name wird eingeblendet |

### Drag & Drop
- **Hinzufügen:** Datei, Programm, Ordner oder Link (aus Explorer, Startmenü oder Browser) **zwischen** zwei Icons fallen lassen.
  Die Leiste zeigt mit einem Strich, wo das neue Icon landet.
- **Sortieren:** Ein Icon greifen und an die neue Stelle ziehen.
- **Öffnen mit …:** Eine Datei **auf** ein Programm-Icon ziehen. Das Programm öffnet die Datei.
- **Kopieren in …:** Dateien **auf** ein Ordner-Icon ziehen. Sie werden in diesen Ordner kopiert.
- **Gruppe bilden:** Ein Icon auf ein anderes ziehen und dort kurz (¾ Sekunde) halten.
  Gruppen öffnen sich per Klick als Liste. Zieht man etwas auf eine Gruppe und wartet kurz, klappt sie von selbst auf.
- **Entfernen:** Rechtsklick → „Aus der Leiste entfernen“. Ein Fehlgriff lässt sich mit Rechtsklick → „Rückgängig“ zurücknehmen.

Entfernen löscht nur den Eintrag in der Leiste, nie das Programm oder die Originaldatei.
Sollen Icons nicht versehentlich verschoben werden: Rechtsklick → **Leiste sperren**.

## Schnellsuche (das „geniale Extra“)
**Strg + Alt + Leertaste** (oder Klick auf das Tray-Icon) öffnet eine Suche in der Bildschirmmitte:
- Findet alle Icons der Leiste und alle installierten Apps, auch Store-Apps wie „Rechner“.
  Wortanfänge und Abkürzungen genügen, z. B. „dream“ oder „ad dw“ für Adobe Dreamweaver.
- Ohne Eingabe stehen die zuletzt benutzten Programme oben.
- Rechnet: `17*23+4` eingeben, Enter kopiert das Ergebnis.
- Öffnet Webadressen und Pfade direkt (`www.example.com`, `https://…`, `C:\Temp`).
- Enter startet, Umschalt+Enter als Admin, **Strg+Enter legt eine gefundene App in die Leiste**, Alt+Enter öffnet den Speicherort, Esc schließt.

## Einstellungen (Rechtsklick → Einstellungen …)
Position (unten/oben/links/rechts oder frei schwebend), Bildschirm, Symbolgröße, hell/dunkel,
Glaseffekt, Tastenkürzel der Suche, **Mit Windows starten**, Datenordner.

## Daten, Sicherung, Sync
- Gespeichert wird in `%APPDATA%\QuickDock` (`items.json` plus Kopien der Verknüpfungen im Unterordner `Links`).
  Der Ordner der alten Symbolleiste kann danach also weg, die Leiste hängt nicht mehr davon ab.
- **Sicherung exportieren / importieren** im Rechtsklick-Menü erzeugt bzw. liest eine ZIP-Datei.
- **Datenordner** in den Einstellungen z. B. auf einen OneDrive-/Dropbox-Ordner legen, dann haben mehrere PCs dieselbe Leiste.
  Änderungen von einem anderen PC werden automatisch übernommen.
- **Portabel:** eine leere Datei `portable.txt` neben die `QuickDock.exe` legen. Dann liegen die Daten im Unterordner `Data`.

## Umstieg auf Windows 11
1. `QuickDock.exe` (und am besten den ganzen Ordner) auf den neuen PC kopieren.
2. Unter Windows 10 eine Sicherung exportieren und auf dem neuen PC importieren, oder den Datenordner per Sync teilen.
3. In den Einstellungen „Mit Windows starten“ einschalten.

Unter Windows 10 kann die alte Symbolleiste weg, sobald alles passt: Rechtsklick auf die Taskleiste → Symbolleisten → die alte Leiste (z. B. „Tools“) abhaken.

## Befehlszeile
- `QuickDock.exe /search` öffnet die Suche (startet QuickDock bei Bedarf). Praktisch z. B. für eine Maustaste.
- `QuickDock.exe /exit` beendet QuickDock sauber.

## Bauen
Die `QuickDock.exe` liegt nicht im Repository. Man erzeugt sie mit `build.ps1` in PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Es braucht kein Visual Studio, der C#-Compiler von Windows genügt.
Eine laufende QuickDock-Instanz wird dabei automatisch beendet. Quellcode: `src\`.
Tritt ein Fehler auf, steht er in `%APPDATA%\QuickDock\error.log`.
