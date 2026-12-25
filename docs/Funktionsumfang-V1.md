# c2ZipZip – Funktionsumfang Version 1 (Vorschlag)

Noch nicht freigegeben. **(V)** = mein Vorschlag, noch nicht von dir bestätigt.

## 1. Oberfläche
- Layout nach den Vorlagen in `docs/vorlagen`, eigener Name, eigene Symbole.
- Dunkel (Standard) und Hell; Deutsch und Englisch.
- Navigation: App-Menü, „Job Monitor“, „Storage“.
- App-Menü (V): Einstellungen (Sprache, Design, Namensschema), Info, Beenden.
- Buttonleiste und Rechtsklick bieten dasselbe an; unpassende Befehle sind ausgegraut.
- (V) Die Umschalter Standard/Compact, Tree/List und „Sort and Filter“ entfallen; sortiert wird per Spaltenkopf.

## 2. Storage
- Speicher hinzufügen, bearbeiten, entfernen. Entfernen löscht nur den Eintrag, keine Sicherungen.
- Assistent: Art (Ordner oder Laufwerk) → Name, Beschreibung → Pfad, maximale ZIP-Größe.
- ZIP-Größe: (V) Standard 2 GB.
- Spalten (V): Name, Status, Typ, Kapazität (Balken), laufender Auftrag, mittlere Rate.
- (V) Kennungsdatei am Ziel: Stimmt sie nicht (anderes Laufwerk unter demselben Buchstaben), wird nicht geschrieben.

## 3. Auftrag
- Name, Beschreibung, Quellen links, Voll und Inkrementell rechts.
- Quellen: Baum mit Haken / rotem X / leer / Teilauswahl; Reiter „Selection Details“ als Textliste derselben Regeln mit Hinzufügen, Bearbeiten, Löschen.
- (V) Vorrang: Die genauere Pfadregel gewinnt; Muster wie `*.tmp` gelten überall.
- Optionen: Speicher, Aufbewahrung, Komprimierung, Vorab-Zählung (V: Standard ein).
- Komprimierung (V): Aus (1:1-Kopie), Schnell, Normal, Maximal (jeweils ZIP).
- Aufbewahrung: Zahl und Einheit; (V) Tage/Wochen/Monate, Standard Voll 2 Wochen, Inkrementell 1 Woche.
- Zeitplan und Verify: sichtbar, ausgegraut, ohne Funktion.
- Keine Verschlüsselung (übernimmt das Crypt-Laufwerk).

## 4. Sicherungslauf
- Start von Hand, Voll und Inkrementell getrennt.
- Ohne vorhandene Vollsicherung läuft automatisch eine Vollsicherung.
- (V) „Geändert“ = Größe oder Änderungszeit weicht vom Katalog ab.
- Ablage: Ordner je Auftrag, darunter `{Datum}_{Zeit}_{Typ}`.
- ZIP-Betrieb: eigenständige ZIPs; nur übergroße Dateien werden geteilt, (V) so, dass man sie ohne die App wieder zusammensetzen kann.
- Vorhandene Sicherungen werden nie geändert.
- Geöffnete oder nicht lesbare Dateien: überspringen, im Log nennen.
- (V) Verknüpfungspunkte (Junctions, symbolische Links) werden nicht verfolgt, aber genannt.
- (V) Ein Auftrag zur Zeit, weitere warten.
- (V) Abgebrochene Läufe gelten als unvollständig und zählen nicht zur Kette.
- (V) Die App muss während eines Laufs geöffnet sein; Schließen fragt nach.

## 5. Aufbewahrung
- Automatisch, nur ganze Ketten (Voll samt Inkrementellen), nie die letzte vollständige.
- (V) Eine Kette fällt erst weg, wenn alle ihre Läufe abgelaufen sind.

## 6. Job Monitor, Protokoll, Status
- Oben Aufträge als Baum (Auftrag → Voll, Inkrementell), unten Verlauf.
- Befehle (V): Neu, Bearbeiten, Löschen, Jetzt starten, Abbrechen, Log öffnen, Verlaufseintrag löschen.
- Ohne Funktion bei uns und deshalb weggelassen (V): Priority, Hold, Test Run, Server-Spalte, Deduplizierung.
- Doppelklick auf laufenden Auftrag: Statusfenster. Doppelklick im Verlauf: HTML-Log.
- HTML-Log: schlicht, gut lesbar, Warnungen orange, Fehler rot; „geschrieben“, nie „hochgeladen“.

## 7. Katalog und Prüfsummen
- SQLite, lokal und als Kopie am Ziel nach jedem Lauf.
- (V) Prüfsumme SHA-256 je Datei und je ZIP.

## Nicht in Version 1
Restore, Verify-Lauf, Zeitplan, VSS, Upload-Status, gleichzeitige Schreibzugriffe (nur im Aufbau vorgesehen), weitere Reiter.

## Bauabschnitte zum Testen (V)
1. 0.1: Hauptfenster, Designs, Sprachen.
2. 0.2: Storage und Aufträge samt Quellenauswahl.
3. 0.3: Sicherung 1:1 und ZIP, Katalog.
4. 0.4: Verlauf, HTML-Log, Statusfenster, Aufbewahrung.
