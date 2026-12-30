# WindowGrid

**Deutsch** · [English version](README.en.md)

<table>
  <tr>
    <td><img src="Screenshots/hell.png" alt="Einstellungen, hell"></td>
    <td><img src="Screenshots/dunkel.png" alt="Einstellungen, dunkel"></td>
  </tr>
  <tr>
    <td align="center">Hell</td>
    <td align="center">Dunkel</td>
  </tr>
</table>

Autor: Günther Schoder · [www.westmc002.de](https://www.westmc002.de)

Fenster beim Ziehen per Raster anordnen – ein moderner Nachbau der bekannten WindowGrid-Idee für Windows 10 und 11. Ein Fenster an der Titelleiste ziehen, die **Leertaste** drücken, und auf dem Monitor erscheint ein Raster. Die Felder markieren, die das Fenster einnehmen soll, und die Maustaste loslassen – das Fenster füllt genau diesen Bereich.

## Funktionen

- **Größe im Raster:** Leertaste halten, zum Startfeld fahren, Leertaste loslassen, dann die Größe aufziehen – die Auswahl erscheint in der Windows-Akzentfarbe mit Größe in Pixeln und Feldern. Statt der Leertaste geht auch die rechte Maustaste, z. B. bei Programmen, die die Tastatur selbst abfangen
- **Verschieben im Raster:** beim Ziehen Strg drücken – das Fenster behält seine Größe und rastet an den Rasterlinien ein
- **Freie Felder zum Rand:** gestrichelte Maßlinien zeigen, wie viele Felder auf jeder Seite frei sind; gleiche Abstände werden hervorgehoben
- **Zentrieren** mit einer Taste (Standard C)
- **Raster feiner oder gröber** mit dem Mausrad (1/16 bis 4-fach)
- **Schnellzonen 1–9:** mit einer Ziffer auf einen gespeicherten Bereich springen, Umschalt+Ziffer speichert die aktuelle Auswahl; Editor mit Vorschau
- **Layouts (Idee von Vaso73):** Zonen mit gemeinsamen Trennlinien bequem einstellen und mit den Schnellzonen verknüpfen; vorbelegt mit „Hälften“ und „Drittel“
- **Schnellzonen ohne Maus:** Strg+Win+Alt+1–9 setzt das aktive Fenster auf eine Schnellzone
- **Rest des Bildschirms füllen:** füllt ein Fenster eine ganze Seite, bietet WindowGrid im freien Streifen daneben die anderen offenen Fenster zur Auswahl an
- **Raster je Monitor:** eigene Spalten und Zeilen für jeden Monitor
- **Ausnahmen:** Programme, bei denen WindowGrid nichts tut
- **Feinjustieren mit den Pfeiltasten**
- **Letzte Auswahl wiederholen:** Leertaste zweimal schnell drücken
- **Alle Tasten frei belegbar**
- **Sprachen:** Deutsch, Englisch und Slowakisch – automatisch nach der Windows-Anzeigesprache oder fest eingestellt; weitere Sprachen, wenn jemand sie beisteuert
- Funktioniert mit **mehreren Monitoren** und **unterschiedlicher Skalierung je Monitor**
- **Tray-Symbol** mit Menü im Windows-11-Stil, Hell/Dunkel und Windows-Akzentfarbe
- **Autostart** ohne Administratorrechte; zieht man ein Fenster eines Programms mit Adminrechten, bietet WindowGrid jedes Mal an, mit Adminrechten neu zu starten, alternativ über „Mit Administratorrechten neu starten“ im Tray-Menü
- **Updates:** sieht kurz nach jedem Start auf GitHub nach einer neuen Version und aktualisiert sich auf Klick oder auf Wunsch automatisch im Leerlauf (Updates sind signiert und werden nur mit gültiger Signatur installiert; ein gescheitertes automatisches Update wird erst nach dem nächsten Programmstart wiederholt) – die Einstellungen bleiben erhalten
- **Export/Import** der Einstellungen, z. B. für einen zweiten Rechner
- **Ohne Installation:** entpacken und starten – die Einstellungen liegen in `%LOCALAPPDATA%\WindowGrid\WindowGrid.ini`

Die ausführliche Anleitung steht in [Anleitung.txt](Anleitung.txt) (englisch: [Manual.txt](Manual.txt)).

## Installation

1. Das ZIP `WindowGrid-<Version>.zip` aus den [Releases](https://github.com/WestMc002/WindowGrid/releases) herunterladen.
2. In einen eigenen Ordner mit Schreibrechten entpacken (z. B. `C:\Tools\WindowGrid`) und `WindowGrid.exe` starten – keine Installation nötig. Die Einstellungen landen in `%LOCALAPPDATA%\WindowGrid\WindowGrid.ini`.
3. Optional: in den Einstellungen „Mit Windows starten“ einschalten.

Voraussetzungen: Windows 10 oder 11 mit .NET Framework 4.x (in Windows enthalten).

Tipp für Windows 11: die Andocklayouts am oberen Bildschirmrand ausschalten (Einstellungen › System › Multitasking), damit sie sich nicht mit dem Raster überlagern. Im Einstellungsfenster gibt es dafür einen Knopf.

## Selbst kompilieren

`Erstellen.bat` im Projektordner starten. Sie

- kompiliert mit dem C#-Compiler des .NET Framework 4 (keine weitere Software nötig),
- vergibt die Versionsnummer automatisch (Haupt.Neben.Jahr.MonatTag),
- bewahrt die bisherige EXE auf und sichert das Projekt unter `Backup`,
- fragt am Ende nach „1 Nur Testbau“ oder „2 Release“ (ohne Antwort nach 10 Sekunden 1). „2 Release“ erstellt zusätzlich das signierte Paket und startet eine Test-VM; das geht nur mit dem Signaturschlüssel des Herausgebers, zum Selbstkompilieren reicht „1 Nur Testbau“.

## Screenshots

<table>
  <tr>
    <td><img src="Screenshots/raster-hell.png" alt="Raster beim Ziehen, hell"></td>
    <td><img src="Screenshots/raster-dunkel.png" alt="Raster beim Ziehen, dunkel"></td>
  </tr>
  <tr><td colspan="2" align="center">Größe im Raster anpassen</td></tr>
  <tr>
    <td><img src="Screenshots/zentriert-hell.png" alt="Zentriertes Fenster, hell"></td>
    <td><img src="Screenshots/zentriert-dunkel.png" alt="Zentriertes Fenster, dunkel"></td>
  </tr>
  <tr><td colspan="2" align="center">Zentriert, gleiche Abstände hervorgehoben</td></tr>
  <tr>
    <td><img src="Screenshots/layouts-hell.png" alt="Layouts, hell"></td>
    <td><img src="Screenshots/layouts-dunkel.png" alt="Layouts, dunkel"></td>
  </tr>
  <tr><td colspan="2" align="center">Layouts mit gemeinsamen Trennlinien</td></tr>
  <tr>
    <td><img src="Screenshots/zonen-hell.png" alt="Schnellzonen, hell"></td>
    <td><img src="Screenshots/zonen-dunkel.png" alt="Schnellzonen, dunkel"></td>
  </tr>
  <tr><td colspan="2" align="center">Schnellzonen bearbeiten</td></tr>
  <tr>
    <td><img src="Screenshots/menue-hell.png" alt="Tray-Menü, hell"></td>
    <td><img src="Screenshots/menue-dunkel.png" alt="Tray-Menü, dunkel"></td>
  </tr>
  <tr><td colspan="2" align="center">Tray-Menü</td></tr>
  <tr>
    <td><img src="Screenshots/info-hell.png" alt="Info, hell"></td>
    <td><img src="Screenshots/info-dunkel.png" alt="Info, dunkel"></td>
  </tr>
  <tr><td colspan="2" align="center">Info über WindowGrid</td></tr>
</table>

## Projektaufbau

| Ordner / Datei | Inhalt |
|---|---|
| `Quellcode` | C#-Quellcode und Manifest |
| `Resources` | eingebettete Ressourcen (Icon, Logo) |
| `Screenshots` | Bilder für diese Seite |
| `Release` | signiertes Release-Paket (ZIP und Manifest) |
| `Erstellen.bat` | Build-Skript |
| `Anleitung.txt` | Anleitung (Deutsch) |
| `Manual.txt` | Anleitung (Englisch) |

## Mitwirkende

Danke an [Vaso73](https://github.com/Vaso73) für die englische und slowakische Übersetzung der Oberfläche und die Fensterauswahl für den restlichen Bildschirm (Pull Request #1).

## Lizenz

GNU General Public License v3.0 oder später – [LICENSE](LICENSE).

© 2026 Günther Schoder

**Ausnahme:** Das GS-Logo (`Resources/GS-Logo.png`) ist von der GPL ausgenommen. Alle Rechte vorbehalten; es darf nur zusammen mit diesem Programm in unveränderter Form weitergegeben werden.

Dieses Projekt ist ein unabhängiger Nachbau, angeregt durch die Freeware WindowGrid (2016). Es enthält keinen Code daraus und ist nicht mit deren Autor verbunden.

Dieses Projekt ist nicht mit Microsoft verbunden und wird nicht von Microsoft unterstützt; Windows ist eine Marke der Microsoft Corporation.
