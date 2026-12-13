# ToolRow

**Die Schnellstart-Symbolleiste, die Windows 11 gestrichen hat – zurück und besser.**

[English](README.md) · [Download](https://github.com/madmus2025/ToolRow/releases/latest) · [Video](https://motion.zappmedia.com/showcase/toolrow/)

Unter Windows 10 konnte man einen Ordner mit Verknüpfungen als Symbolleiste in die Taskleiste hängen. Windows 11 kann das nicht mehr.
ToolRow bringt sie als schmale Icon-Leiste direkt neben der Taskleiste zurück. Die Leiste reserviert ihren Platz wie die Taskleiste,
maximierte Fenster bleiben also frei. Optisch passt sie mit Glaseffekt zu Windows 11.

![ToolRow über der Taskleiste von Windows 11](docs/screenshots/hero.png)

- Eine kleine `.exe`, keine Installation. Es braucht nur das .NET Framework 4.8, das bei Windows 10 und 11 dabei ist.
- Übernimmt beim ersten Start die alte Symbolleiste von Windows 10, in derselben Reihenfolge.
- Oberfläche auf Deutsch und Englisch, umschaltbar in den Einstellungen.

**So sieht das in Aktion aus**, in einem Video von 60 Sekunden (auf Englisch):

<a href="https://motion.zappmedia.com/showcase/toolrow/"><img src="docs/screenshots/video.jpg" width="640" alt="ToolRow in einem Video von 60 Sekunden, zum Abspielen klicken"></a>

## Was in die Leiste passt

Nicht nur Programme. Alles, was sich unter Windows öffnen lässt, passt in die Leiste:

![Ein Laufwerk, ein Ordner, eine Tabelle und eine Webseite neben den Apps](docs/screenshots/kinds.png)

- **Programme** und **Store-Apps**.
- **Dateien** und Dokumente. Sie öffnen sich im passenden Programm.
- **Ordner** und **ganze Laufwerke**. Sie öffnen sich im Explorer, und Dateien, die man darauf zieht, werden dorthin kopiert.
- **Webseiten (URLs):** einen Link oder die Adresse aus dem Browser in die Leiste ziehen, oder Rechtsklick → *Hinzufügen* → *Webseite (URL) …*
- **Verknüpfungen** (`.lnk`, `.url`), auch die aus der alten Symbolleiste. ToolRow legt eine eigene Kopie an, das Icon funktioniert also auch dann noch, wenn das Original gelöscht ist.
- **Windows-Werkzeuge**, die in ToolRow eingebaut sind: Lautstärkemixer, Bildschirmhelligkeit, Monitoreingang, Nachtmodus, Mikrofon stumm,
  Desktop anzeigen und den Papierkorb (siehe unten).
- **Gruppen** und **Trennlinien**, damit auch eine lange Leiste übersichtlich bleibt.

## Jeder Rand, jeder Bildschirm

Die Leiste sitzt, wo sie passt: **unten, oben, links oder rechts** auf jedem Bildschirm, oder sie **schwebt** frei.
Links und rechts wird sie zur senkrechten Spalte. Passen nicht alle Icons in eine Reihe, bekommt die Leiste eine zweite.
Die Icons sitzen am Anfang, in der Mitte oder am Ende der Leiste: links, mittig oder rechts, bei einer senkrechten Leiste oben, in der Mitte oder unten.

<table>
  <tr>
    <td><img src="docs/screenshots/pos-top.png" alt="ToolRow oben am Bildschirm"><br><sub>Oben, mittig, dunkel</sub></td>
    <td><img src="docs/screenshots/pos-left.png" alt="ToolRow als senkrechte Leiste links"><br><sub>Links, senkrecht</sub></td>
  </tr>
  <tr>
    <td><img src="docs/screenshots/pos-right.png" alt="ToolRow als senkrechte Leiste rechts, hell"><br><sub>Rechts, hell</sub></td>
    <td><img src="docs/screenshots/pos-float.png" alt="ToolRow als schwebende Leiste"><br><sub>Schwebend, am Griff verschiebbar</sub></td>
  </tr>
</table>

Bei mehreren Monitoren wählt man den Bildschirm, zum Beispiel eine senkrechte Leiste links auf dem zweiten Monitor,
während der Hauptbildschirm frei bleibt:

![ToolRow am linken Rand des linken Monitors bei drei Monitoren](docs/screenshots/multi-monitor.png)

## Drag & Drop

![Ein Ordner wird zwischen zwei Icons abgelegt](docs/screenshots/drag-drop.png)

- **Hinzufügen:** Programm, Datei, Ordner, Laufwerk oder Link (aus Explorer, Startmenü oder Browser) **zwischen** zwei Icons fallen lassen.
  Ein Strich zeigt, wo das neue Icon landet. Ohne Ziehen: Rechtsklick → *Hinzufügen* → Programm oder Datei, Ordner oder Laufwerk, Webseite oder installierte App.
- **Sortieren:** Icon greifen und an die neue Stelle ziehen.
- **Öffnen mit:** Eine Datei **auf** ein Programm-Icon ziehen, das Programm öffnet sie.
- **Kopieren nach:** Dateien **auf** ein Ordner-Icon ziehen, sie werden dorthin kopiert.
- **Gruppe bilden:** Ein Icon auf ein anderes ziehen und dort kurz halten.
- **Entfernen:** Rechtsklick → *Aus der Leiste entfernen*. Doch nicht? Rechtsklick → *Rückgängig*.

Entfernen löscht nur den Eintrag in der Leiste, nie das Programm oder die Originaldatei.
Damit nichts versehentlich verrutscht: Rechtsklick → *Leiste sperren*.

## Gruppen

Hält die Leiste kurz: Eine Gruppe öffnet sich als Liste. *Alle starten* öffnet alles darin auf einmal,
zum Beispiel alle Werkzeuge für ein Projekt. Zieht man etwas auf eine Gruppe und wartet kurz, klappt sie auf.

![Eine geöffnete Gruppe mit vier Apps](docs/screenshots/group.png)

## Lautstärkemixer

Ein Lautstärkemixer im Stil von Windows 11, direkt in der Leiste: Rechtsklick → *Hinzufügen* → *Windows-Werkzeug* → *Lautstärkemixer*. Ein Klick auf sein Icon öffnet ihn.

![Der Lautstärkemixer über seinem Icon in der Leiste](docs/screenshots/mixer.png)

- Oben das Ausgabegerät, darunter jedes Programm, das Ton abspielt, jeweils mit eigenem Regler und Stumm-Taste.
  Der helle Teil eines Reglers zeigt, was gerade spielt.
- Ein Klick auf den Gerätenamen wechselt das Ausgabegerät (Lautsprecher, Kopfhörer, Monitor …).
- Mausrad über einer Zeile: 2 % pro Raste. Die Pfeiltasten ändern die Lautstärke des Geräts, M schaltet es stumm, Esc schließt.
- Zwei Kopien eines Programms (etwa zwei portable Thunderbirds) unterscheidet der Mixer an ihrem Ordner.
- In der Leiste zeigt das Icon die Lautstärke. Das Mausrad darüber ändert sie, ein Mittelklick schaltet stumm.
- Die Knöpfe oben öffnen die Soundeinstellungen und den klassischen Mixer von Windows.
- Auch über die Suche (`Lautstärke` oder `Mixer` tippen) oder mit `ToolRow.exe /mixer`, etwa auf einer Maustaste oder einem Tastenkürzel.

## Weitere Windows-Werkzeuge

Rechtsklick → *Hinzufügen* → *Windows-Werkzeug*, oder den Namen in die Suche tippen (Strg+Enter legt sie in die Leiste).
Der Tooltip jedes Icons zeigt den Stand: die Helligkeit, den Eingang jedes Monitors, an oder aus, stumm, wie voll der Papierkorb ist.

![Die Bildschirmhelligkeit über ihrem Icon in der Leiste](docs/screenshots/brightness.png)

- **Bildschirmhelligkeit:** ein Regler für jeden Monitor, von links nach rechts, wie sie stehen. Externe Monitore stellt ToolRow über DDC/CI ein,
  also dieselbe Einstellung wie mit den Tasten am Monitor, den Bildschirm eines Laptops so wie Windows. Ein Monitor, der sich nicht einstellen lässt
  (DDC/CI im Monitormenü aus, ein Fernseher), sagt das. Mausrad über einer Zeile: 5 % pro Raste, sonst im Fenster
  oder über dem Icon in der Leiste: alle Bildschirme zugleich. Darunter sitzt der Schalter für den Nachtmodus.
- **Monitoreingang:** schaltet einen Monitor auf einen anderen Eingang (HDMI, DisplayPort, USB-C …), ohne sein Bildschirmmenü, über DDC/CI.
  Jeder Bildschirm zeigt die Eingänge, die er meldet, der aktuelle ist markiert; ein Klick schaltet um. Rechtsklick auf einen Eingang:
  umbenennen („Laptop“ statt „USB-C“), ausblenden oder einen über seinen Wert hinzufügen; Rechtsklick auf einen Bildschirm: ausblenden.
  Das Auge oben zeigt, was ausgeblendet ist. Manche Monitore verwenden eigene Werte oder antworten nicht mehr, sobald sie einen
  anderen Eingang zeigen: Die lassen sich nur in eine Richtung oder gar nicht umschalten.
- **Nachtmodus:** Ein Klick schaltet das Nachtlicht von Windows ein oder aus, der Mond wird bernsteinfarben, solange es an ist.
  Wurde der Nachtmodus nie eingerichtet, öffnet der Klick seine Einstellungen in Windows.
- **Mikrofon:** Ein Klick schaltet alle Mikrofone stumm, also auch eines, das ein Telefonie-Programm statt des Windows-Standards nutzt.
  Der nächste Klick schaltet die wieder ein, die ToolRow stumm geschaltet hat. Solange es stumm ist, ist das Icon durchgestrichen,
  und das Mausrad ändert den Aufnahmepegel des Standard-Mikrofons.
- **Desktop anzeigen:** minimiert alle Fenster, der nächste Klick holt sie zurück (wie Win+D).
- **Papierkorb:** zeigt, ob er leer oder voll ist. Ein Klick öffnet ihn, Dateien, die man darauf zieht, landen darin (wie im Explorer),
  und sein Rechtsklick-Menü leert ihn (Windows fragt vorher).

## Schnellsuche

**Strg+Alt+Leertaste** (oder Klick auf das Tray-Icon) öffnet eine Suche in der Bildschirmmitte.

![Die Schnellsuche](docs/screenshots/search.png)

- Findet alle Icons der Leiste und auf Wunsch alle installierten Apps, auch Store-Apps.
  Wortanfänge und Anfangsbuchstaben genügen: `vsc` oder `vis co` findet Visual Studio Code.
- Ohne Eingabe stehen die zuletzt benutzten Programme oben.
- Rechnet: `17*23+4` eingeben, Enter kopiert das Ergebnis.
- Öffnet Webadressen und Pfade direkt (`www.example.com`, `https://…`, `C:\Temp`).
- Enter startet, Umschalt+Enter als Administrator, **Strg+Enter legt die App in die Leiste**,
  Alt+Enter öffnet den Speicherort, Esc schließt.

## Maus und Tastatur

| Aktion | Wirkung |
|---|---|
| Klick | Programm, Datei, Ordner, Laufwerk oder Webseite öffnen |
| Umschalt + Klick | Als Administrator ausführen |
| Strg + Klick | Speicherort im Explorer öffnen |
| Mittlere Maustaste | Öffnen (bei einer Gruppe: alle starten, beim Lautstärkemixer: stumm) |
| Mausrad über Lautstärkemixer, Mikrofon oder Bildschirmhelligkeit | Lautstärke, Aufnahmepegel oder Helligkeit ändern |
| Rechtsklick | Menü: umbenennen, bearbeiten, entfernen, Gruppe, Trennlinie, Einstellungen … |
| Maus über einem Icon | Name wird eingeblendet |

## Einstellungen

Rechtsklick → *Einstellungen …*

Sprache, Position, Ausrichtung der Icons, Bildschirm, Symbolgröße (16 bis 48 px), hell oder dunkel (oder wie Windows), Glaseffekt,
Tastenkürzel der Suche, ob die Suche alle installierten Apps zeigt, Sperre, Start mit Windows, die Suche nach Updates und der Datenordner.
Die Sprache steht auf *Automatisch* und folgt der Anzeigesprache von Windows.
Ganz unten: die Version von ToolRow, ein Link zu den Downloads auf GitHub und *Jetzt prüfen*.

## Daten, Sicherung, Sync

- Gespeichert wird in `%APPDATA%\ToolRow`: `items.json` plus Kopien der Verknüpfungen im Unterordner `Links`.
  Nach dem Import hängt die Leiste nicht mehr vom Ordner der alten Symbolleiste ab.
- Jedes Speichern behält die Version davor als `items.json.bak`. Ist `items.json` bei der Anmeldung gerade belegt (Virenscanner oder Sync-Programm),
  wartet ToolRow und versucht es erneut, statt eine leere Leiste zu zeigen, und speichert nichts, bis die Leiste geladen ist.
- **Sicherung exportieren / importieren** (Rechtsklick → *Weitere*) schreibt bzw. liest eine ZIP-Datei.
- **Sync:** Den Datenordner auf OneDrive, Dropbox oder einen anderen synchronisierten Ordner legen, dann haben alle PCs dieselbe Leiste.
  Änderungen von einem anderen PC kommen automatisch an. Position, Größe und Farben bleiben pro PC getrennt.
- **Portabel:** Eine leere Datei `portable.txt` neben die `ToolRow.exe` legen, dann liegen die Daten im Ordner `Data` daneben.

## Umstieg von Windows 10

1. `ToolRow.exe` starten, solange die alte Symbolleiste noch in der Taskleiste steckt. ToolRow findet sie und übernimmt die Icons
   in derselben Reihenfolge. (Später: Rechtsklick → *Weitere* → *Ordner importieren …*)
2. Passt alles, die alte Symbolleiste entfernen: Rechtsklick auf die Taskleiste → *Symbolleisten* → abhaken.
3. Neuer PC: Sicherung exportieren und dort importieren, oder den Datenordner per Sync teilen.
   In den Einstellungen *Mit Windows starten* einschalten.

## Befehlszeile

- `ToolRow.exe /search` öffnet die Suche (startet ToolRow bei Bedarf), praktisch für eine Maustaste oder einen Launcher.
- `ToolRow.exe /mixer` öffnet den Lautstärkemixer (startet ToolRow bei Bedarf), oder schließt ihn, wenn er offen ist. `/brightness` und `/input` machen dasselbe
  für die Bildschirmhelligkeit und den Monitoreingang. `/mic`, `/nightlight`, `/desktop` und `/recyclebin` tun, was ein Klick auf ihr Icon tut.
- `ToolRow.exe /exit` beendet ToolRow sauber.

## Download und erster Start

`ToolRow.exe` unter [Releases](https://github.com/madmus2025/ToolRow/releases/latest) laden und in einen beliebigen Ordner legen.
Die exe ist nicht signiert, daher warnt Windows SmartScreen beim ersten Start eventuell: *Weitere Informationen* → *Trotzdem ausführen*.
Wer mag, baut sie selbst aus dem Quellcode (siehe unten), das dauert ein paar Sekunden.
Den Ordner kann man später verschieben oder umbenennen, auch während ToolRow läuft: *Mit Windows starten* zieht mit an den neuen Ort.

**Updates:** Einmal am Tag fragt ToolRow bei GitHub nach, ob es eine neuere Version gibt, und meldet sie einmal am Tray-Icon
(ein Klick öffnet die Download-Seite). Gesendet wird nur diese Anfrage. In den Einstellungen lässt sich das abschalten.
Zum Aktualisieren ToolRow beenden (Rechtsklick auf die Leiste → *ToolRow beenden*) und die `ToolRow.exe` ersetzen. Icons und Einstellungen bleiben.

## Bauen

Es braucht kein Visual Studio, der C#-Compiler des .NET Framework genügt. In PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Das erzeugt `ToolRow.exe` und beendet vorher eine laufende Instanz. Der Quellcode liegt in `src\`.
Die Screenshots im README rendert `tools\make-screenshots.ps1` mit Demo-Icons und dem echten Zeichencode von ToolRow.
Tritt zur Laufzeit ein Fehler auf, steht er in `%APPDATA%\ToolRow\error.log`.

## Lizenz

MIT, siehe [LICENSE](LICENSE).
