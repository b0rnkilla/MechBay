# MechBay – MW5 Mod Manager

MechBay ist ein Windows-Modmanager für *MechWarrior 5 Mercenaries*. Die erste Testversion prüft verknüpfte Nexus-Dateien auf Updates. Der Benutzer entscheidet über jede Installation. Die Oberfläche lässt sich zwischen Deutsch und Englisch umschalten.

## Einrichtung

Beim ersten Start öffnet MechBay die Einstellungen. Später erreichst du sie über das Zahnrad oben rechts. Über die deutsche oder britische Flagge wählst du die Sprache direkt aus.

Klicke in den Einstellungen auf **MechWarrior.exe auswählen** und wähle die Datei im Spielordner. MechBay prüft, ob der Unterordner `MW5Mercs\Mods` vorhanden ist, und übernimmt den Spielordner. Du kannst auch den Datei- oder Ordnerpfad direkt einfügen. Bestehende Pfade bleiben gültig. Über **Info** links neben den Flaggen findest du die MechBay-Version und den Link zum GitHub-Projekt.

### Zugriff auf den Spielordner

Standardmäßig liest MechBay den Spielordner nur. Die Windows-Ordnerrechte bleiben unverändert. Du kannst Mods zuordnen, Updates prüfen, Dateien vormerken und Profile vergleichen. MechBay speichert Zuordnungen und Einstellungen im eigenen Datenverzeichnis.

Aktiviere für Installationen, das Ein- und Ausschalten von Mods oder Änderungen der Ladereihenfolge **Änderungen im Spielordner für diese Sitzung erlauben** und klicke auf **Übernehmen**. Du bestätigst die Änderungen anschließend einzeln oder für das ausgewählte Profil. Beim nächsten Start ist die Freigabe wieder aus.

MechBay liest die lokale `modlist.json`, die `mod.json` der Modordner und die dort hinterlegten Workshop-Verweise. Ordner ohne `mod.json` werden ignoriert. Workshop-Abonnements und Workshop-Ordner werden nicht verändert.

### Modliste und Ladereihenfolge

**Modverzeichnis öffnen** zeigt den Ordner `MW5Mercs\Mods` im Explorer. Dafür brauchst du keine Schreibfreigabe. Die Modliste zeigt standardmäßig **LO**, **Modname**, **Version**, **Status**, **Konflikte**, **Dateigröße**, **Ordnername** und **oLO**.

- **LO** zeigt die aktuelle Priorität. Oben stehen die Mods mit der höchsten Priorität. **oLO** steht für *Original Load Order* und zeigt den ganzzahligen Wert aus `locOriginalLoadOrder` in der jeweiligen `mod.json`. Fehlt die Angabe, siehst du einen Strich.
- **Dateigröße** zählt die Dateien im lokalen Modordner einschließlich Unterordnern. Verknüpfungen werden übersprungen. **Ordnername** entspricht dem Namen auf der Festplatte.
- Ziehe einen Spaltenkopf zum Verschieben oder seinen Rand zum Anpassen der Breite. Beim Schließen speichert MechBay das Layout unter `%LOCALAPPDATA%\MechBay\columns.json`. Das Spaltensymbol links neben der Kopfzeile setzt die Ansicht zurück.

Mit aktivierter Schreibfreigabe kannst du installierte Mods direkt nach oben oder unten ziehen. Die orange Linie zeigt die Einfügeposition. Bei gefilterter Liste beziehen sich die Positionen weiterhin auf die gesamte Reihenfolge. Die bisherigen Prioritätswerte werden wiederverwendet. Bei Gleichständen hebt MechBay die jeweils höhere Priorität an, bis die Reihenfolge eindeutig ist.

Verschiebe beliebig viele Mods. Orange **LO**-Werte markieren die Änderungen. **Verwerfen** entfernt die Vorschau. Schließe vor **Übernehmen** das Spiel. MechBay sichert die betroffenen Dateien und schreibt die neue Reihenfolge. Die Aktivierung bleibt erhalten. Du kannst sie bei lokalen Mods separat über **Mod aktivieren** oder **Mod deaktivieren** ändern.

### Konflikte und Überschreibungen

MechBay liest beim lokalen Scan die Asset-Pfade aus dem Feld `manifest` der `mod.json`. Die Prüfung funktioniert offline und im Lesemodus. Doppelte Pfade, unterschiedliche Großschreibung und unterschiedliche Schrägstriche zählen als derselbe Pfad. Die Vorschau nach dem Verschieben verwendet den Index im Arbeitsspeicher. **Verwerfen** stellt auch die vorherige Konfliktanzeige wieder her.

- Klicke unter **Meine Modliste** auf die Konfliktzahl, um alle betroffenen Paare und ihre gemeinsamen Assets zu sehen. Jedes aktive Modpaar zählt einmal, unabhängig vom Suchfilter. Ein Klick auf **ungeprüft** filtert aktive Mods ohne nutzbares Manifest, ein zweiter hebt den Filter auf.
- **↑** zählt andere Mods mit niedrigerer Priorität, **↓** andere Mods mit höherer Priorität. **=** steht für gleiche LO. Bei einem Gleichstand an der Spitze bleibt der Vorrang des Assets offen.
- Violette Modnamen überschreiben andere Mods, gelbe werden überschrieben. Rosa bedeutet beides. Rot bedeutet, dass es für jeden deklarierten Pfad eine Mod mit höherer LO gibt. Weiß steht für keine bekannte Überschneidung, Grau für deaktivierte Mods. Blaugrau und ein Fragezeichen kennzeichnen aktive Mods ohne nutzbares Manifest. Das betrifft auch Workshop-Einträge, die nur aus der Modliste bekannt sind.
- Wähle eine Mod und öffne rechts **Konflikte**. Ein Klick auf eine andere Mod zeigt die geteilten Pfade. Ein Doppelklick oder die Eingabetaste springt zur Mod und hebt bei Bedarf einen Filter auf. Violette Zeilen haben Vorrang vor der Auswahl, gelbe haben eine niedrigere LO. In der Pfadliste kannst du suchen und per Rechtsklick oder **Strg+C** den Pfad kopieren.
- Die Detailansicht zählt jeden Pfad pro Mod nur einmal. Bei drei oder mehr Beteiligten kann eine dritte Mod den höchsten Vorrang haben. Deshalb zeigt die Asset-Liste zusätzlich die führende Mod pro Pfad.

Eine Überschneidung kann beabsichtigt sein, etwa bei einem Patch. MechBay wertet die Manifeste aus. Die Prüfung umfasst weder die Inhalte der PAK-Dateien noch das Verhalten im Spiel. MechBay ändert aufgrund eines Konflikts keine Prioritäten oder Aktivierungen automatisch.

### Nexus-Zugang für den privaten Test

Für Dateilisten und Updateprüfungen verwendet jeder Tester den eigenen persönlichen API-Key. Ein kostenloses Nexus-Konto genügt.

1. Klicke unter dem Eingabefeld auf **API-Keys bei Nexus öffnen**. Melde dich bei Bedarf im Browser auf der [Schlüsselseite von Nexus](https://www.nexusmods.com/settings/api-keys) an.
2. Scrolle ganz nach unten zu **Personal API Key**. Erstelle bei Bedarf einen Schlüssel und kopiere ihn.
3. Füge ihn in MechBay ein und klicke auf **Übernehmen**. Für die Updateprüfung kannst du den Browser danach schließen. Für kostenlose Downloads bestätigst du die Datei weiterhin auf der Nexus-Webseite.

MechBay speichert den Schlüssel mit Windows-DPAPI für das aktuelle Konto verschlüsselt unter `%LOCALAPPDATA%\MechBay\nexus.key`. Die Punkte und **API-Key gespeichert** zeigen die vorhandene Schlüsseldatei an. Ein leeres Feld behält den Schlüssel bei. Änderst du ihn auf Nexus, füge den neuen Schlüssel in MechBay ein. **Gespeicherten Schlüssel entfernen** löscht nach **Übernehmen** nur die lokale Kopie. Teile deinen Schlüssel mit niemandem.

### Dateien verknüpfen

Wähle die lokale Mod und klicke auf **Nexus-Datei zuordnen**. Kennt MechBay die Seite noch nicht, steht der Cursor direkt hinter `…/mods/`. Gib dort die ID ein oder füge die vollständige Nexus-URL ein. Über **Mod hinzufügen** kannst du wie bisher mit einem leeren Feld beginnen.

Nach **Dateien laden** öffnet sich die Dateiauswahl. Dort zeigt **Im Browser öffnen** die vollständige Dateiliste der Mod im Standardbrowser. So kannst du bei Nexus die Angaben „Downloaded“ und „Date uploaded“ vergleichen, während der Dialog offen bleibt.

MechBay verwendet eine übergebene `file_id` als Auswahlhilfe. Prüfe Hauptdatei oder Variante, Version und lokalen Ordner. Bestätige die bereits installierte Version nur, wenn du sie kennst. Andernfalls wird die gewählte Datei vorgemerkt. Ein bloßer Vergleich der Versionsbezeichnungen wäre bei vielen Mods unzuverlässig.

Über der Dateiliste zeigt MechBay deinen letzten Nexus-Download für die **gesamte Mod** an. Beim Öffnen der Auswahl fragt MechBay dazu das Feld `viewerDownloaded` der [Nexus-GraphQL-API](https://graphql.nexusmods.com/#definition-Mod) ab. Der Zeitpunkt bleibt im Dialog. Bei fehlender Auskunft erscheint **Kein Datum verfügbar**. Dateien mit einem späteren Upload tragen den Hinweis **Danach hochgeladen**. Der Vergleich lässt offen, ob eine Datei aus einer anderen Quelle installiert wurde.

**Hochgeladen** zeigt das von Nexus gemeldete Upload-Datum der jeweiligen Dateiversion. **MechBay-Download** zeigt den letzten vollständigen Download dieser Version über MechBay ab Version 0.1.2. Alle Zeiten erscheinen in deiner lokalen Zeitzone. Ein Strich bedeutet, dass die Angabe fehlt. Downloads im Browser und manuell ausgewählte Archive erscheinen nicht im lokalen Verlauf. MechBay speichert diesen separat je Spielinstallation in `downloads.json`. Er enthält nur Versions-IDs und Zeitstempel und bleibt bei einem Profilexport lokal.

Beim Start und beim Übernehmen der Einstellungen liest MechBay die lokalen Mods im Hintergrund ein. Ist die automatische Prüfung aktiviert, fragt MechBay anschließend die verknüpften Dateireihen ab. Die mittige Anzeige nennt Fortschritt und Modname. In der Fußleiste stehen die letzte Übersicht und die Spielversion.

Die Updateprüfung vergleicht die Reihenfolge der Dateiversionen innerhalb derselben Nexus-Dateireihe. Einträge mit unklarer Zuordnung oder fehlgeschlagener Abfrage sind gesondert gekennzeichnet. Die API von Nexus ist teilweise experimentell. Ein Update bestätigt keine Spiel- oder DLC-Kompatibilität. MechBay merkt sich beim Zuordnen und Installieren die lokale Version und Buildnummer aus `mod.json`. Ändert sich eine dieser Angaben, gilt die bisherige Datei als unbestätigt. Ist die lokale Version in der Nexus-Dateireihe eindeutig älter, erscheint ein Update. Bei unklarer Zuordnung erscheint **Zu prüfen**. Ein Austausch bei unveränderten Angaben ist so nicht erkennbar.

### Nexus-Links in MechBay öffnen

Für **Mod manager download** wählst du in den Einstellungen **nxm:// für MechBay aktivieren**. Ist bereits ein Programm eingetragen, zeigt MechBay dessen Namen an. **Nein** lässt alles unverändert. **Ja** registriert MechBay sofort für dein Windows-Konto und öffnet bei Bedarf die Windows-Standardapps. Wähle dort für **NXM** die App **MechBay** und bestätige die Auswahl. Der bisherige Anbieter bleibt registriert.

Zurück in MechBay sollte **MechBay öffnet nxm://-Links** stehen. Über **Windows-Standardapps öffnen** kannst du die Auswahl nachholen. Sie gilt für alle Spiele und bleibt nach dem Schließen aktiv. MechBay verarbeitet nur die MW5-Datei, die du im offenen Downloadfenster ausgewählt hast.

Ab Version 0.1.7 aktualisiert MechBay beim normalen Start seinen eigenen registrierten EXE-Pfad. Schließe bei einem Ordnerwechsel die alte Version und starte die neue einmal direkt. Über **nxm:// von MechBay lösen** entfernst du die MechBay-Registrierung. Wähle bei Bedarf anschließend in Windows eine andere Standard-App.

### Kostenlose Downloads

**Vorgemerkt** bedeutet, dass eine konkrete Zieldatei in der Warteschlange steht. Die Zahl der Updates zählt nur Einträge im Status **Update**. Das Öffnen von **Downloads** startet keinen Download. Ohne Schreibfreigabe kannst du die Nexus-Seite aufrufen und mit dem Browser herunterladen. Das Archiv bleibt am Speicherort deines Browsers.

1. Schließe MW5. Erlaube Änderungen nur, wenn du tatsächlich installieren willst.
2. Öffne **Downloads**, wähle eine Datei und klicke auf **Download bestätigen**. Über **Auf Nexus öffnen** gelangst du zur Downloadseite.
3. Mit aktiver `nxm://`-Verknüpfung und Schreibfreigabe öffnet MechBay bei unterstützten Dateien die Dateiliste. Lass den MechBay-Dialog offen, klicke bei der gewünschten Version auf **Mod manager download** und bestätige die Übergabe an MechBay im Browser. Alternativ lädst du die Datei über **Manual download** herunter und wählst sie in MechBay über **Archiv auswählen** aus.
4. MechBay entpackt das Archiv zunächst in einen temporären Ordner unter `MW5Mercs\.MechBay`. Kontrolliere Archiv, Dateiversion und Ziel. Erst nach **Installieren** übernimmt MechBay die Mod in `MW5Mercs\Mods`. Neue Mods werden deaktiviert installiert. Eine bestehende Installation behält ihre Priorität, Aktivierung und ihr Verzeichnis `Config`.

Im Downloadfenster siehst du die geladene Datenmenge und den Fortschritt. Nach der Meldung **Download abgeschlossen** kannst du den Nexus-Tab schließen. Prüfe Zielordner und Version und bestätige mit **Installieren**. Nach erfolgreicher Installation verschwindet die Vormerkung. Die neueste bekannte Version einer nicht fixierten Dateireihe erhält den Status **Aktuell**.

MechBay speichert eigene Downloads unter `%LOCALAPPDATA%\MechBay\Installations\<Kennung>\Downloads`. Unvollständige Übertragungen und nach erfolgreicher Installation nicht mehr benötigte Archive werden entfernt. Bleibt ein vollständig geladenes Archiv nach einem Fehler oder Abbruch übrig, findest du es über **Downloadordner öffnen** im Ergebnisfenster und in den Einstellungen. Manuell ausgewählte Archive bleiben immer an ihrem ursprünglichen Speicherort.

MechBay sucht in ZIP-, 7z- und RAR-Archiven nach einem eindeutigen Modordner mit `mod.json` und mindestens einer `.pak`-Datei unter `Paks`. Der Modordner darf auch in einem weiteren Unterordner liegen. Beilagen wie eine README neben dem Modordner werden ignoriert. Dateien im Modordner bleiben erhalten, einschließlich Unterordnern und Zusatzdateien in `Resources`.

Die Strukturprüfung gibt keine Auskunft über Spielversion, DLC-Kompatibilität oder Konflikte mit anderen Mods. Beim manuellen Import musst du die Identität des Archivs selbst bestätigen. MechBay vergleicht die Datei intern mit der Prüfsumme eines importierten Profils, sofern vorhanden. Installiere nur vertrauenswürdige Mods. Archive mit mehreren Mods, unsicheren Pfaden oder ausführbaren Zusatzprogrammen werden abgelehnt. Ein anderer Zielordner als der zugeordnete wird nicht überschrieben.

### Sicherungen

**Sicherungsordner öffnen** in den Einstellungen öffnet `MW5Mercs\.MechBay`. Bei einem Update enthält `Backup-JJJJ-MM-TT-HHmmss` die bisherige `modlist.json` und den bisherigen Modordner unter seinem tatsächlichen Namen. Änderungen der Prioritäten und der Aktivierung werden getrennt unter `Order-JJJJ-MM-TT-HHmmss` gesichert. Die Zeitangabe ist lokal. Gibt es in derselben Sekunde weitere Sicherungen, hängt MechBay eine laufende Nummer an.

Bei einem Fehler während des Austauschs versucht MechBay, den ursprünglichen Stand direkt wiederherzustellen. Eine spätere Wiederherstellung erfolgt manuell. Beachte dabei, dass die gesicherte `modlist.json` die gesamte damalige Modliste enthält. Vorhandene Sicherungen bleiben erhalten. Bei großen Mods auf ausreichend freien Speicherplatz achten.

### Profile

Eine `.mw5profile`-Datei enthält die aktive Modliste mit Prioritäten, verfügbaren Nexus-IDs und optionalen Archivprüfsummen. Sie enthält weder Zugangsdaten noch Archive. Im Profilvergleich sind identische Einträge grün, fehlende Mods rot und abweichende Versionen oder Prioritäten gelb markiert.

**Fehlende Dateien vormerken** sucht für fehlende und abweichende Mods die genauen Profilversionen auf Nexus. Die Vormerkung bleibt beim Neustart erhalten. Bestätigst du die Installation bei übereinstimmender Spielversion, aktiviert MechBay die jeweilige Mod direkt mit der Priorität aus dem Profil. Weitere Mods bleiben unverändert. Nur **Version fixieren** legt eine dauerhafte Fixierung fest. Bei alten Fixierungen ohne eindeutigen Ursprung kannst du **Fixierung aufheben** wählen.

**Aktive Mods und Loadorder übernehmen** gleicht die gesamte Liste ab und deaktiviert zusätzliche aktive Mods. Dafür müssen die Versionen eindeutig zugeordnet und die Spielversionen gleich sein. Unbekannte oder Workshop-Dateien musst du selbst abgleichen. Modoptionen und Spielstände werden nicht synchronisiert.

## Projekt und Tests

Voraussetzungen für die Entwicklung sind Windows x64 und ein .NET-10-SDK mit WPF-Unterstützung. Öffne `MechBay.slnx` oder nutze PowerShell.

```powershell
dotnet restore MechBay.slnx
dotnet build MechBay.slnx -m:1
dotnet test MechBay.Tests/MechBay.Tests.csproj
dotnet publish MechBay/MechBay.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o artifacts/MechBay-win-x64
```

Tests erzeugen temporäre eigene Installationen. Optional kann `MECHBAY_PREVIEW` auf einen existierenden Ausgabeordner für WPF-Vorschauen zeigen. `MECHBAY_ARCHIVE_SAMPLES` aktiviert zusätzlich den Test zweier eigener Archive `probe.rar` und `probe.7z` mit dem Modordner `Probe`, dem Anzeigenamen `Probe` und einer Beispieldatei in `Paks`.

## Projektstatus

Privater Test-Build. Die echte Nexus-Dateiabfrage und der vollständige Browserablauf mit einem angemeldeten Konto sowie das Laden durch MW5 müssen praktisch validiert werden. Eine geführte Workshop-Migration und ein Wiederherstellungsdialog stehen noch aus.

Die [Nexus-Richtlinie zur API-Nutzung](https://help.nexusmods.com/article/114-api-acceptable-use-policy) gestattet persönliche Schlüssel für private Nutzung und einen begrenzten Testkreis. Für eine öffentliche Anwendung muss das Projektteam mit einem Test-Build den Nexus-Support zur Registrierung kontaktieren. Die Anmeldung per Single Sign-on (SSO) ist optional. Vor einer öffentlichen Veröffentlichung ist auch die Lizenzierung zu klären.
