# Changelog

## 0.4.32 (2026-12-25)
- Über-Fenster wie bei c2flux: Bild, Copyright, Links zu GitHub und Hilfe, Unterstützen-Knopf.

## 0.4.31 (2026-12-25)
- Nach dem Import einer Sicherung überschreibt der Neustart den importierten Upload-Stand nicht mehr; der Export schreibt ihn vorher aktuell.

## 0.4.30 (2026-12-25)
- Die Einstellungssicherung enthält jetzt auch den Upload-Stand.

## 0.4.29 (2026-12-25)
- Upload-Zeile nur im ausgeklappten Auftrag; die Auftragszeile zeigt den laufenden Upload mit Play-Symbol (fehlende Dateien rot).

## 0.4.28 (2026-12-25)
- Die Upload-Zeile erscheint schon während des Laufs („x von bisher y“).

## 0.4.27 (2026-12-25)
- Mit rcloneWinLE verbunden: nach jedem Lauf eine eigene Upload-Zeile mit Fortschritt, Live-Fenster mit Protokoll, Abschnitt „Upload“ im HTML-Protokoll und Eintrag im Verlauf. Braucht rcloneWinLE 0.7.24.0 für die Zeiten.

## 0.4.26 (2026-12-25)
- Zahlenfelder (überfällige Sicherungen, Aufbewahrung) breiter; vier Stellen sind neben dem Löschkreuz sichtbar.

## 0.4.25 (2026-12-25)
- Auftragsliste: Spalte „Letzte Sicherung“; überfällige Aufträge werden rot (Einstellungen, Standard 7 Tage, 0 = aus).
- Aufträge mit allen Einstellungen kopieren (Menüband und Rechtsklick).

## 0.4.24 (2026-12-25)
- Quellen-Übersicht: lange Namen brechen um und laufen nicht mehr unter die Bildlaufleiste.

## 0.4.23 (2026-12-25)
- Quellen-Übersicht im Auftrag als kompakter Baum mit denselben Kästchen wie in der Auswahl; Doppelklick oder Eingabetaste öffnet die Auswahl an diesem Ordner.

## 0.4.22 (2026-12-25)
- Sicherungsauswahl: Pfeiltasten springen von Zeile zu Zeile statt über die Kästchen; die Leertaste schaltet die Auswahl um.

## 0.4.21 (2026-12-25)
- Warnungen ignorieren, je Auftrag: geöffnete (gesperrte) Dateien, eigene Ordner/Muster (Sicherungsoptionen → Warnungen) oder direkt im Protokoll markieren („Warnungen ignorieren…“). Ignorierte Einträge stehen im Protokoll in der Gruppe „Ignoriert“.

## 0.4.20 (2026-12-25)
- Sicherungssätze: Spalte „Sicherungsdatum“ (vorher „Datum“); Standardreihenfolge Auftrag, Sicherungsdatum, Größe, Ablaufdatum, Sicherungsmethode, Faktor.

## 0.4.19 (2026-12-25)
- Protokoll: gleichartige Meldungen (z. B. übersprungene Dateien) als aus- und einklappbare Gruppen.
- Hinweise zum Hochladen in Statusfenster, Protokoll und Verschiebe-Rückfrage entfernt.

## 0.4.18 (2026-12-25)
- Start der Zeile „Inkrementell“: Wurde mehr ausgewählt, fragt die App, ob Vollsicherung oder trotzdem inkrementell.

## 0.4.17 (2026-12-25)
- Upload-Zustand zeigt auch „wird in der Cloud geprüft“ und „nicht angekommen“ (mit rcloneWinLE ab 0.7.23.0); grüner Haken erst danach.

## 0.4.16 (2026-12-25)
- Live-Verbindung zu rcloneWinLE (ab 0.7.22.0), in den Einstellungen einschaltbar: Upload-Zustand im Cloud-Symbol unter Speicher und im Live-Fenster.

## 0.4.15 (2026-12-25)
- Speicher: „Inventar“ (Knopf und Kontextmenü) stellt den Katalog aus der Kopie am Ziel oder aus den Sicherungsdateien wieder her.
- Protokoll: größere Schrift, Dauer in Worten, Datenmengen in KB/MB/GB, Kompressionsfaktor.

## 0.4.14 (2026-12-25)
- Wurde seit der letzten Vollsicherung mehr ausgewählt, läuft statt einer inkrementellen automatisch eine Vollsicherung.

## 0.4.13 (2026-12-25)
- Reiter in allen Fenstern mit roter Linie beim aktiven Reiter.
- Quellen-Übersicht nennt die gewählten Ordner mit vollem Pfad und zählt die Ausschlüsse.

## 0.4.12 (2026-12-25)
- Inkrementeller Lauf, der in der Auswahl gar keine Datei findet, endet „Mit Warnungen“.
- Auftragsfenster: Quellen umschaltbar zwischen Übersicht und Auswahldetails.
- Protokoll öffnet in einem eigenen Fenster der App; Größe und Position werden gemerkt.

## 0.4.11 (2026-12-25)
- Fehler behoben: War ein ganzes Laufwerk als Quelle gewählt, wurde nichts gesichert und der Lauf trotzdem als erfolgreich gemeldet.

## 0.4.10 (2026-12-25)
- Befehlsleiste: kurze, einzeilige Beschriftungen; die Leiste ist niedriger.

## 0.4.9 (2026-12-25)
- Speicher bearbeiten: Der Knopf neben dem Pfad heißt jetzt „Pfad ändern…“.

## 0.4.8 (2026-12-25)
- Speicher bearbeiten: Auftragsordner auf diesem Speicher lassen sich samt Sicherungen unter neuem Namen verschieben.

## 0.4.7 (2026-12-25)
- Auftragsfenster zeigt den Zielordner; abweichende Auftragsordner lassen sich umbenennen.
- Speicher bearbeiten ist jetzt eine Seite statt des Assistenten.
- Speicher verschieben: Daten mitnehmen (mit Prüfung) oder nur den Pfad ändern.

## 0.4.6 (2026-12-25)
- Spaltenbreite: Ziehpfeil erscheint jetzt auf dem Spaltentrenner.
- Auftragsordner heißen z. B. `D_Daten_Paperless`; Trennzeichen einstellbar.
- Backup-Sätze: neue Spalte „Faktor“ für die Kompression.

## 0.4.5 (2026-12-25)
- Speichersymbol (Ordner, Festplatte, Cloud) auch in der Spalte „Speicher“ von Auftragsliste und Verlauf.

## 0.4.4 (2026-12-25)
- Auftragsverlauf: Symbol für Voll bzw. Inkrementell vor dem Namen.

## 0.4.3 (2026-12-25)
- Doppelklick auf einen Speicher zeigt seine Backup-Sätze mit Ablaufdatum und Größe; abgelaufene blau.
- Doppelklick auf einen Satz zeigt seinen Inhalt.
- Backup-Sätze von Hand ablaufen lassen; bei abhängigen Sätzen wird gefragt, was gelöscht werden soll.
- Speicherart Ordner, Festplatte oder Cloud wählbar und änderbar (Symbol).

## 0.4.2 (2026-12-25)
- Fortschritt in Prozent in der Auftragsliste und im Statusfenster.
- Spalten aller Tabellen verschiebbar; Rechtsklick auf den Spaltenkopf blendet sie ein und aus. Wird gemerkt.
- Statussymbole; fehlgeschlagene Zeilen rot, mit Warnungen orange.
- Einstellungen, Aufträge, Verlauf, Katalog und Logs sicherbar und wiederherstellbar.
- Speicherorte einstellbar, Standard unterhalb des Programmordners.

## 0.4.1 (2026-12-25)
- Meldungen und Rückfragen im Design der App statt als helle Windows-Fenster.
- Ausschlussprofile: anlegen beim Auftrag oder unter „Profilverwaltung“, mehrere auf einmal hinzufügen.
- Ausschlüsse im Format von FreeFileSync (`*\bin\`, `\Claude\cache\`, `*.tmp`, …).
- Viele Zeilen auf einmal einfügen, auch mit Strg+V direkt in die Liste.

## 0.4.0 (2026-12-25)
- Sicherung: Voll und Inkrementell, als ZIP oder 1:1-Kopie; große Dateien werden geteilt, vorhandene Sicherungen nie geändert.
- Katalog (SQLite) mit Prüfsummen, lokal und als Kopie am Ziel.
- Starten, Abbrechen, Warteschlange; Rückfrage beim Schließen während eines Laufs.
- Auftragsverlauf, HTML-Log und Fenster „Auftragsaktivität“.
- Aufbewahrung: nur ganze Ketten, nie die neueste vollständige.
- Einstellung für das Namensschema der Sicherungsordner.

## 0.2.0 (2026-12-25)
- Speicher anlegen (Assistent), ändern und entfernen; Zustand und Belegung in der Liste.
- Aufträge anlegen, ändern und löschen, mit Voll und Inkrementell, Aufbewahrung und Komprimierung.
- Quellenauswahl mit Baum (Haken, rotes X, leer) und Textansicht der Regeln samt Mustern wie `*.tmp`.
- Menüknopf schließt das Menü beim zweiten Klick.
- Ruhige Buttonleiste: feste Breite, gleiche Gruppierung in beiden Ansichten.
- Noch ohne Funktion: Sicherung starten, Verlauf, Zeitplan, Verify.

## 0.1.2 (2026-12-25)
- Menüknopf links oben zeigt das neue App-Symbol.

## 0.1.1 (2026-12-25)
- Neues App-Symbol (Speicher mit Kopie).

## 0.1.0 (2026-12-25)
- Erster Stand: Hauptfenster mit Job Monitor und Storage, App-Menü, Einstellungen (Sprache, Design Dunkel/Hell), Deutsch und Englisch. Befehle noch ohne Funktion (ausgegraut).
