# Changelog

## 0.5.0 (2026-12-31)
- Beim Start werden Einstellungen, Kataloge und Protokolle automatisch in den Ordner der Einstellungssicherung kopiert: höchstens einmal am Tag, nur nach Änderungen, die letzten drei bleiben. Zurückholen wie bisher über das Wiederherstellen der Einstellungen.

## 0.4.86 (2026-12-27)
- Auswahllisten lassen sich mit einem Auftrag verknüpfen (Quellenauswahl, „Listen verknüpfen…“): Ihre Ausschlussmuster gelten dann so, wie die Liste aktuell ist.
- Verknüpfte Muster lassen sich nur im Auftrag abschalten oder für alle aus der Liste entfernen; eigene Muster können per Rechtsklick in eine Liste übernommen werden.
- Die Auswahldetails sind in Quellen, ausgeschlossene Ordner und Dateien sowie Ausschlussmuster gegliedert.

## 0.4.85 (2026-12-27)
- Klick auf ein rotes X aus einem Muster fragt jetzt: „Nur hier sichern“ oder „Muster entfernen“.
- In den Auswahldetails steht eine Ausnahme eingerückt unter ihrem Muster. Wird das Muster gelöscht, verschwindet sie mit.

## 0.4.84 (2026-12-27)
- Der Strich für „teilweise ausgewählt“ ist orange.
- Auftragsfenster und Quellenauswahl starten immer mit der Baumansicht.

## 0.4.83 (2026-12-27)
- Ein rotes X aus einem Ausschlussmuster lässt sich anklicken: Der Haken gilt als Ausnahme für diesen Ordner bzw. diese Datei und wird gesichert. Ein weiterer Klick nimmt die Ausnahme zurück.

## 0.4.82 (2026-12-27)
- Quellenauswahl und Auftragsübersicht zeigen jetzt auch, was Ausschlussmuster weglassen: rotes X statt Haken (Tooltip nennt das Muster), blauer Schrägstrich am Ordner darüber.

## 0.4.81 (2026-12-27)
- Neu je Auftrag (Optionen, Methode): geöffnete Dateien über eine Windows-Schattenkopie sichern (VSS), Standard aus. Windows fragt bei jedem Lauf nach Administratorrechten; klappt es nicht, sichert der Lauf wie bisher und das Protokoll nennt den Grund.

## 0.4.80 (2026-12-27)
- Neu in den Einstellungen: beim Minimieren bzw. Schließen in den Infobereich (Systray). Ein erneuter Start holt das Fenster zurück.
- „Letzte 30 Tage“: eine Lücke vor jeder neuen Woche.
- Pfeile im Kalender und in der Wochenansicht sehen gleich aus; nach einem Klick bleibt kein Rahmen mehr stehen.

## 0.4.79 (2026-12-27)
- „Jobs 7 Tage“: zusätzliche Ansicht „Letzte 30 Tage“ mit Balken, die die verfügbare Breite füllen. ◀▶ schaltet zwischen 7, 14 und 30 Tagen.

## 0.4.78 (2026-12-27)
- „Jobs 7 Tage“: Die Pfeile zum Umschalten waren in 0.4.77 abgeschnitten und sind jetzt sichtbar.

## 0.4.77 (2026-12-27)
- „Upload nicht bestätigt“ nennt jetzt den Grund, wenn die rcloneWinLE-Verbindung aus ist oder rcloneWinLE nicht antwortet.
- Ist die Verbindung aus und wird in die Cloud gesichert, fragt die App beim Start und beim Speichern eines Auftrags, ob sie verbinden soll.
- Läufe ohne neue Daten ändern den Upload-Stand eines Auftrags nicht mehr; es zählt der letzte Lauf, der etwas geschrieben hat.
- „Jobs 7 Tage“: beide Pfeile sichtbar, kleiner und rechtsbündig; Kopftext „Letzte 14 Tage“.

## 0.4.76 (2026-12-27)
- Die App merkt sich die Ansicht: Hauptreiter, geöffneter Speicher, Reiter in den Fenstern, Teiler, Sortierung, aufgeklappte Aufträge und Größe/Lage der Fenster.
- „Jobs 7 Tage“: Auftrag steht links, die Tage rechts; über die Pfeile im Spaltenkopf zwischen 7 Tagen und 2 Wochen umschaltbar.

## 0.4.75 (2026-12-27)
- Suchfeld dezenter: graue Lupe, kein Rahmen, nur ein dunkelgrauer Strich darunter (auch bei Fokus), je 2 Pixel Abstand oben und unten.
- „Backup & Restore“: neuer Reiter „Jobs 7 Tage“ neben dem Kalender, je Auftrag eine Zeile mit den letzten sieben Tagen. Klick auf einen Tag zeigt unten die Läufe dieses Auftrags.
- Auftragsfenster: Ordnernamen und Pfade stehen einzeilig und enden mit „…“.

## 0.4.74 (2026-12-27)
- Die Suche ist jetzt ein Feld direkt oben links über jeder Tabelle und durchsucht alle sichtbaren Spalten; das Aufklappfenster entfällt.
- Alle Tabellen erlauben Mehrfachauswahl mit Strg und Umschalt.
- Mehrere Verlaufseinträge samt Logs, Aufträge oder Speicher lassen sich gemeinsam löschen (eine Rückfrage). Befehle für einzelne Einträge sind dann ausgegraut.
- Der Verlauf im Statusfenster hat dasselbe Kontextmenü wie die anderen Verlaufstabellen.

## 0.4.73 (2026-12-27)
- Jede Tabelle hat oben links ein Filter-/Suchsymbol: kleines Fenster mit Suchtext und Spaltenwahl. Solange gefiltert wird, steht der Suchtext neben dem Symbol.
- Die Ansicht „Auftragsverlauf“ hat jetzt dasselbe Kontextmenü wie der Verlauf im Job Monitor (Log, Anpassen, Löschen), ebenso die Entf-Taste.
- Verlaufstabellen im Hauptfenster: Enter öffnet den Eintrag.

## 0.4.72 (2026-12-26)
- Upload nach einem Spiegel-Lauf: Verfolgt werden nur noch die in diesem Lauf geschriebenen Dateien, nicht mehr der ganze Spiegelordner. „lädt hoch“ endet damit früher, und das Spiegeln wird nicht mehr durch ständiges Einlesen des Ziels gebremst.

## 0.4.71 (2026-12-26)
- Spiegeln in die Cloud kopiert bis zu 8 kleine Dateien (bis 8 MB) gleichzeitig; größere weiterhin einzeln. Ordner, Festplatten und NAS wie bisher.

## 0.4.70 (2026-12-26)
- Spiegeln in die Cloud verlässt sich auf den Katalog: Unveränderte Dateien werden nicht mehr im Ziel nachgesehen. Direkt im Ziel gelöschte Dateien werden dort erst wieder kopiert, wenn sich die Quelle ändert. Ordner, Festplatten und NAS prüfen weiter.

## 0.4.69 (2026-12-26)
- Geändert: Geschützt wird die aktuellste Sicherung je Auftrag und Speicher (samt allem, worauf sie aufbaut), nicht mehr die älteste. Die Einstellung heißt „Aktuellste Sicherung immer aufbewahren“ und ist ab Werk eingeschaltet.

## 0.4.68 (2026-12-26)
- Rechtsklick auf Auftrag, Teil oder Verlaufseintrag: „Auftragsverlauf“ öffnet den Verlauf dieses Auftrags in einem eigenen Fenster.
- Backup-Sätze lassen sich aufbewahren (kein automatisches und kein manuelles Löschen) und kommentieren; neue Spalte „Kommentar“. Aufbewahrte Sätze sind grün.
- Ein Spiegel ist von Anfang an aufbewahrt und damit grün statt rot.
- Neue Einstellung „Älteste Sicherung immer aufbewahren“, ab Werk eingeschaltet.
- Neue Einstellung für die Aufbewahrung von Auftragsverlauf und Protokollen (0 = unbegrenzt, Vorgabe). Der jeweils letzte Lauf bleibt.
- Ältere Programmversionen kennen „Aufbewahren“ nicht und löschen solche Sätze wie gewohnt.

## 0.4.67 (2026-12-26)
- Spiegeln greift je Datei seltener auf das Ziel zu: Neue Dateien werden direkt geschrieben, jeder Ordner wird nur einmal geprüft. Das hilft vor allem bei Cloud-Laufwerken mit vielen kleinen Dateien.

## 0.4.66 (2026-12-26)
- Die Spalte „Auftragstyp“ unterscheidet bei Aufträgen „Sicherung“, „Sicherung (kompr.)“ und „Spiegel“.

## 0.4.65 (2026-12-26)
- Spiegeln: Der Unterordner im Speicher ist frei wählbar (Vorgabe: Auftragsname). Ziel- und Versionsordner werden auf der Seite „Sicherungsart“ angezeigt.
- Alte Versionen liegen jetzt unter „Versions\<Unterordner>“ im Speicher.
- Bei genau einem Quellordner liegt sein Inhalt direkt im Unterordner.
- Ein Ordner, in dem schon etwas anderes liegt, wird nicht als Ziel angenommen.
- Der Spiegel-Satz ist rot, und „Ablauf“ weist vor dem Löschen darauf hin.
- Vorhandene Spiegel bleiben in ihrem Ordner und in ihrem Aufbau.

## 0.4.64 (2026-12-26)
- Sicherungsoptionen neu aufgeteilt: Allgemein, Zeitplan, Speicher, Sicherungsart, Aufbewahrung, Verify, Warnungen. „Sicherungsart“ und „Aufbewahrung“ sind eigene Seiten.

## 0.4.63 (2026-12-26)
- Spiegeln: Alte Versionen lassen sich zusätzlich nach Anzahl je Datei begrenzen, unabhängig von den Tagen (0 = unbegrenzt).

## 0.4.62 (2026-12-26)
- Neue Sicherungsart „Spiegeln“ (Sicherungsoptionen, Seite Speicher): Der Zielordner zeigt den aktuellen Stand der Quellen als normale Dateien, ohne ZIP. Kopiert wird nur Neues und Geändertes, im Ziel wird nichts gelöscht.
- Überschriebene Dateien wandern in einen Versionsordner neben dem Spiegel und werden dort 30 Tage aufbewahrt (je Auftrag einstellbar, 0 = unbegrenzt).
- Im Inhalt des Backup-Satzes sind Dateien, die es in der Quelle nicht mehr gibt, orange markiert.
- Ein Katalog mit Spiegelsicherung lässt sich mit älteren Programmversionen nicht lesen.

## 0.4.61 (2026-12-26)
- Ein gelungener Verify heißt jetzt „Erfolgreich“ statt „Bestanden“.

## 0.4.60 (2026-12-26)
- Bei „Mit Warnungen“ ist nur noch der Auftragsstatus orange, nicht mehr die ganze Zeile. Das gilt für Aufträge und Auftragsverlauf.

## 0.4.59 (2026-12-26)
- Verify auf Ordnern und Laufwerken: Auswahl „Aus“, „Schnell“ (Dateien vorhanden, Größe, Inhaltsverzeichnis der ZIPs) oder „Prüfsummen“. Neue Aufträge beginnen mit „Schnell“, bestehende mit Verify behalten „Prüfsummen“.
- Geändert: Nach einer Sicherung wird dort nur noch die neue Sicherung geprüft, von Hand gestartet die letzte Vollsicherung mit ihren inkrementellen Sicherungen. Beschädigte Sicherungen werden erneut geprüft und bleiben rot, bis sie in Ordnung sind oder eine neue Vollsicherung sie ablöst.
- Geändert: Beim Programmstart läuft kein wartender oder unterbrochener Verify mehr von selbst an. Er steht als „Nicht vollständig geprüft“ da und lässt sich von Hand starten.

## 0.4.58 (2026-12-26)
- „Zusammenfassen…“ entfernt in Aufträgen auch Ausschlüsse, die nicht wirken, weil ihr Ordner nicht mehr ausgewählt ist. Die Vorschau nennt sie einzeln.

## 0.4.57 (2026-12-26)
- Behoben: „Zusammenfassen…“ erkennt jetzt auch Muster, die vom Quellordner aus zählen, etwa `\Claude\cache\`. Ordner, die innerhalb eines Ausschlusses angehakt sind, bleiben ausgewählt.

## 0.4.56 (2026-12-26)
- Geändert: Beim Hinzufügen mehrerer Auswahllisten wird jedes Ausschlussmuster nur noch einmal übernommen, statt für jeden Ordner ausgeschrieben zu werden. Es gilt damit für alle Ordner des Auftrags; ein Hinweis nennt Muster, die auch andere Listen betreffen.
- Neu: „Zusammenfassen…“ in den Auswahldetails macht aus den bisher vervielfachten Ausschlüssen wieder einzelne Muster, mit Vorschau. Das löst keine neue Vollsicherung aus.
- Neu: Auswahllisten und die Auswahl eines Auftrags lassen sich als Textdatei exportieren und importieren, ein Eintrag je Zeile.
- Neu: Filterfeld und Anzahl der Einträge über Auswahldetails und Warnungslisten.

## 0.4.55 (2026-12-26)
- Deutlich schnellere Sicherung bereits gepackter Dateien (Videos, Bilder, Archive): Kleine Proben zeigen, ob Packen etwas bringt; sonst kommt die Datei unverändert ins ZIP.
- Größere Dateien werden gleichzeitig gelesen und geschrieben statt abwechselnd.
- Behoben: Mit der Komprimierung „Schnell“ konnten ZIPs etwas größer werden als eingestellt.

## 0.4.54 (2026-12-26)
- Bei fortgesetzten Sicherungen zählt der Fortschritt die ganze Sicherung statt nur den Rest. Das Statusfenster zeigt zusätzlich „Übernommen“, die geschätzte Größe ist die Gesamtgröße.

## 0.4.53 (2026-12-26)
- Neue Vollsicherung automatisch nach einer Anzahl Tagen oder inkrementeller Sicherungen, je Auftrag unter Sicherungsoptionen → Speicher. Es zählt, was zuerst erreicht ist; 0 = aus (Standard, auch für bestehende Aufträge).

## 0.4.52 (2026-12-26)
- Programmsymbol mit getauschten Farben: blauer Hintergrund, Datenträger und Pfeil in Orange.

## 0.4.51 (2026-12-26)
- Kurze Aussetzer des Speichers lassen eine Sicherung nicht mehr scheitern: Sie wartet, bis derselbe Speicher wieder da ist, und schreibt nur das angefangene ZIP neu. Wartezeit unter Einstellungen → Sicherung (Standard 5 Minuten, 0 = nicht warten).
- Abgebrochene Sicherungen werden beim nächsten Lauf fortgesetzt, voll und inkrementell. Fertige ZIPs bleiben, nur Fehlendes und Geändertes wird gesichert. Abschaltbar unter Einstellungen → Sicherung.
- Der Zwischenstand wird nach jedem ZIP gespeichert und übersteht damit auch einen Absturz des Programms.

## 0.4.50 (2026-12-26)
- Eine fehlende Quelle ist nur noch eine Warnung und lässt sich ignorieren. Solange sie fehlt, werden ältere Sicherungen nicht gelöscht. Fehlen alle Quellen, gilt der Lauf weiter als fehlgeschlagen.
- Bricht die Verbindung zum Speicher während der Sicherung ab, sagt das Protokoll das jetzt verständlich.

## 0.4.49 (2026-12-26)
- Restore aus der Cloud mit Staging: ZIPs, von denen genug gebraucht wird, werden einzeln heruntergeladen, geprüft und danach gelöscht. Ein/Aus und Schwelle unter Einstellungen → Restore, Ordner unter Speicherorte.
- Diagnose beim Restore, live und im Protokoll: Nadelöhr, Staging und eine Indikator-Zeile zum Weitergeben. Eine unpassende Schwelle wird mit dem besseren Wert genannt.

## 0.4.48 (2026-12-26)
- Statusfenster nach Quelle und Ziel geordnet: Quellordner, Quelldatei, Zielordner, Zieldatei.
- Neu: „Zieldatei“ zeigt die gerade geschriebene Datei, bei ZIPs mit bisheriger und höchster Größe.
- Beim Restore ist die Quelle das ZIP im Backup und das Ziel die wiederhergestellte Datei.

## 0.4.47 (2026-12-26)
- Buttonleiste: Backup, Restore und Verify stehen gemeinsam in der Gruppe „Neuer Job“.
- Kontextmenü der Aufträge neu geordnet: zuerst Starten und Abbrechen, dann Bearbeiten, Kopieren, Löschen, danach Restore und zuletzt „Neuer Backup-Job“ und „Neuer Verify-Job“.

## 0.4.46 (2026-12-26)
- Behoben: Im Statusfenster zeigt „Verzeichnis“ beim Sichern den Ordner der aktuellen Datei statt des zuletzt durchsuchten Ordners.

## 0.4.45 (2026-12-26)
- Behoben: Das Statusfenster eines Auftrags zeigt die Zeile „Upload“ nur noch bei Cloud-Speichern.

## 0.4.44 (2026-12-26)
- Sicherungsoptionen und Verify-Eigenschaften richten sich nach dem Speicher: Verify-Stufen und Upload-Name erscheinen nur noch bei Cloud-Speichern. Ausgeblendete Einstellungen bleiben gespeichert.
- Behoben: Bei Ordnern und Laufwerken ließ sich Verify ohne gewählte Cloud-Stufe nicht speichern.
- Der Verify-Name steht jetzt bei den Namen der Teilaufträge; „Voll“ heißt in den Dialogen einheitlich „Vollsicherung“.

## 0.4.43 (2026-12-26)
- Aus „Profile“ werden „Auswahllisten“: Ordner und Ausschlüsse, zentral gespeichert, mit Ordnerbaum bearbeitbar, kopierbar und aus vorhandenen Aufträgen anlegbar. Vorhandene Profile bleiben erhalten.
- Eine oder mehrere Auswahllisten lassen sich direkt im Auftrag hinzufügen. Ausschlussmuster gelten dabei nur für die Ordner ihrer Liste; überschneiden sich Listen, nennt ein Hinweis die betroffenen Ausschlüsse.

## 0.4.42 (2026-12-26)
- Neu: Restore. Ein Assistent holt Dateien und Ordner aus einem Sicherungsstand zurück, an den ursprünglichen oder einen anderen Ort. Aufruf im Job Monitor, unter Speicher und an jedem Backup-Satz.
- Jede Datei wird vor dem Ablegen mit ihrer Prüfsumme verglichen. Vorhandene Dateien bleiben unangetastet, solange nichts anderes gewählt ist.
- Neuer Reiter „Backup & Restore“: Kalender mit dem Ergebnis jedes Tages, die Läufe des gewählten Tages und einmalige Aufträge. „Anpassen“ öffnet einen früheren Restore mit seinen Einstellungen.
- Menüleiste: „Sicherungen“ und „Neu“ heißen jetzt „Backup“.
- Der Auftragsverlauf behält seine Sortierung, wenn neue Einträge dazukommen.

## 0.4.41 (2026-12-26)
- „Abbrechen“ geht auch bei hängenden Uploads (Upload- oder Auftragszeile).

## 0.4.40 (2026-12-26)
- Auftragsliste: neue Spalten „Verarbeitet“, „Fortschritt“ und „Durchsatz“; „Bytes“ heißt jetzt „Größe“. Der Auftragsstatus nennt nur noch den Zustand.

## 0.4.39 (2026-12-26)
- Gespeicherte Namen werden beim Start nicht mehr umgeschrieben (in 0.4.38 geschah das bei Verify-Namen).

## 0.4.38 (2026-12-26)
- Automatische Namen einheitlich „Auftrag - Teil“: Voll, Inkrementell, Verify und Upload.

## 0.4.37 (2026-12-26)
- Das Zurücklesen nach dem Schreiben ist entfallen, Sicherungen werden schneller. Geprüft wird, was unter „Verify“ gewählt ist.

## 0.4.36 (2026-12-26)
- Verify-Stufen je Vollsicherung und Inkrementell wählbar: Zurücklesen, Cloud-Prüfsumme, Gegenprüfung mit dem rclone-Cache (braucht rcloneWinLE 0.7.26) und Download-Vergleich (Standard: aus).
- Das Protokoll nennt je Datei, was jede Stufe ergeben hat.

## 0.4.35 (2026-12-26)
- Sicherungsoptionen: neuer Punkt „Allgemein“ mit dem Auftragsnamen; unter „Verify“ lassen sich Verify, Name und Download-Probe einstellen.
- Voll, Inkrementell, Upload und Verify sind einzeln umbenennbar; Namensfelder zeigen immer den Vorschlag, wenn kein eigener Name vergeben ist.
- Verify-Aufträge: eigene Zeile unter dem Auftrag, nach jeder Sicherung oder von Hand. Cloud-Speicher über rcloneWinLE ab 0.7.25 (Prüfsumme der Cloud und Download-Probe), Ordner und Laufwerke durch Zurücklesen.
- Jede geschriebene Datei wird nach dem Schreiben zurückgelesen und verglichen.
- Grüner Haken am Auftrag erst, wenn Upload bestätigt und Verify bestanden ist.
- Prüfergebnisse je Datei im Live-Protokoll und HTML-Protokoll; nicht prüfbare Fälle werden gelb und automatisch wiederholt.

## 0.4.33 (2026-12-26)
- Upload-Unterbrechungen und Fortsetzungen mit Zeit, Prozent und Menge im Live-Protokoll und im HTML-Protokoll.
- Protokollfenster: Reiter „Speicher und ZIP-Dateien“.
- Name „c² ZipZip - Backup & Recovery“ in Titelleiste und Über-Fenster; Menüpunkt „Hilfe“ öffnet das Wiki.
- Einstellungen mit Gruppen auf der linken Seite; englische Platzhalter im Namensschema.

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
