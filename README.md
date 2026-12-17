# MechBay – MW5 Mod Manager

MechBay ist ein Windows-Modmanager für *MechWarrior 5 Mercenaries*. Die erste Testversion prüft verknüpfte Nexus-Dateien auf Updates. Der Benutzer entscheidet über jede Installation. Die Oberfläche lässt sich zwischen Deutsch und Englisch umschalten.

## Einrichtung

Beim ersten Start öffnet MechBay die Einstellungen. Später erreichst du sie über das Zahnrad oben rechts. Über die deutsche oder britische Flagge wählst du die Sprache direkt aus.

Klicke in den Einstellungen auf **MechWarrior.exe auswählen** und wähle die Datei im Spielordner. MechBay prüft, ob der Unterordner `MW5Mercs\Mods` vorhanden ist, und übernimmt den Spielordner. Du kannst auch den Datei- oder Ordnerpfad direkt einfügen. Bestehende Pfade bleiben gültig. Oben rechts in den Einstellungen steht die MechBay-Version.

### Zugriff auf den Spielordner

Standardmäßig liest MechBay den Spielordner nur. Die Windows-Ordnerrechte bleiben unverändert. Du kannst Mods zuordnen, Updates prüfen, Dateien vormerken und Profile vergleichen. MechBay speichert Zuordnungen und Einstellungen im eigenen Datenverzeichnis.

Aktiviere für Installationen, das Ein- und Ausschalten von Mods oder Änderungen der Ladereihenfolge **Änderungen im Spielordner für diese Sitzung erlauben** und klicke auf **Übernehmen**. Du bestätigst die Änderungen anschließend einzeln oder für das ausgewählte Profil. Beim nächsten Start ist die Freigabe wieder aus.

MechBay liest die lokale `modlist.json`, die `mod.json` der Modordner und die dort hinterlegten Workshop-Verweise. Ordner ohne `mod.json` werden ignoriert. Workshop-Abonnements und Workshop-Ordner werden nicht verändert.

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

Die Updateprüfung vergleicht die Reihenfolge der Dateiversionen innerhalb derselben Nexus-Dateireihe. Einträge mit unklarer Zuordnung oder fehlgeschlagener Abfrage sind gesondert gekennzeichnet. Die API von Nexus ist teilweise experimentell. Ein Update bestätigt keine Spiel- oder DLC-Kompatibilität. Bei externen Änderungen an einer verknüpften Mod die Zuordnung erneut überprüfen.

### Kostenlose Downloads

**Vorgemerkt** bedeutet, dass eine konkrete Zieldatei in der Warteschlange steht. Die Zahl der Updates zählt nur Einträge im Status **Update**. Das Öffnen von **Downloads** startet keinen Download. Ohne Schreibfreigabe kannst du die Nexus-Seite aufrufen und mit dem Browser herunterladen. Das Archiv bleibt am Speicherort deines Browsers.

1. Schließe Spiel und Load Order Configurator. Erlaube Änderungen nur, wenn du tatsächlich installieren willst.
2. Öffne **Downloads**, wähle eine Datei und klicke auf **Download bestätigen**. Über **Auf Nexus öffnen** gelangst du zur Downloadseite.
3. Lade das Archiv im Browser herunter und wähle es in MechBay aus. Alternativ kann MechBay in den Einstellungen auf Wunsch `nxm://` für das Windows-Benutzerkonto registrieren, falls das Protokoll frei ist. Diese Zuordnung gilt für alle Spiele und bleibt auch nach dem Schließen aktiv. Über **nxm:// von MechBay lösen** kannst du sie wieder entfernen. MechBay verarbeitet nur zum offenen Dialog passende MW5-Links. Lass den Dialog während **Mod manager download** offen. Eine bestehende Belegung durch Vortex oder andere Programme bleibt bestehen.
4. MechBay entpackt das Archiv zunächst in einen temporären Ordner unter `MW5Mercs\.MechBay`. Kontrolliere Archiv, Dateiversion und Ziel. Erst nach **Installieren** übernimmt MechBay die Mod in `MW5Mercs\Mods`. Neue Mods werden deaktiviert installiert. Eine bestehende Installation behält ihre Priorität, Aktivierung und ihr Verzeichnis `Config`.

Bei der Übernahme über `nxm://` liegt das Archiv nur vorübergehend unter `%LOCALAPPDATA%\MechBay\Installations`. MechBay entfernt diese temporäre Datei auch beim Abbrechen. Nach erfolgreicher Installation verschwindet die Vormerkung. Die neueste bekannte Version einer nicht fixierten Dateireihe erhält den Status **Aktuell**.

Beim manuellen Import musst du die Identität des Archivs selbst bestätigen. Die Größenprüfung und die lokal berechnete SHA-256-Prüfsumme allein belegen die Herkunft nicht. Installiere nur vertrauenswürdige Mods. Ausführbare Zusatzprogramme, mehrere Modordner in einer Datei und komplexe Installationen mit Plugins unterstützt der erste Installer nicht. Unterstützt werden ZIP, 7z und RAR mit einem einzelnen Modordner, `mod.json` und mindestens einer PAK-Datei. Ein anderer Zielordner als der zugeordnete wird nicht überschrieben.

Vor Schreibvorgängen werden Sicherungen unter `MW5Mercs\.MechBay` abgelegt. Alte Sicherungen werden nicht automatisch gelöscht. Bei großen Mods auf ausreichend freien Speicherplatz achten. Bei einer fehlgeschlagenen Übernahme versucht MechBay, den ursprünglichen Stand direkt wiederherzustellen. Ein Prozessabbruch oder Stromausfall kann eine manuelle Wiederherstellung aus dem Sicherungsordner erfordern.

### Profile

Eine `.mw5profile`-Datei enthält die aktive Modliste mit Prioritäten, verfügbaren Nexus-IDs und optionalen Archivprüfsummen. Sie enthält weder Zugangsdaten noch Archive. Der Import zeigt Abweichungen an. **Fehlende Dateien vormerken** sucht die konkreten Dateiversionen. Nach dem Installieren das Profil erneut vergleichen. Aktivierung und Prioritäten können erst übernommen werden, wenn die Versionen eindeutig zugeordnet und die Spielversionen gleich sind. Für fehlende, unbekannte oder Workshop-Dateien ist ein manueller Abgleich erforderlich. Modoptionen und Spielstände werden nicht synchronisiert.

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

Privater Test-Build. Die echte Nexus-Dateiabfrage und der vollständige Browserablauf mit einem angemeldeten Konto sowie das Laden durch MW5 müssen praktisch validiert werden. Eine geführte Workshop-Migration, automatischer Konfliktabgleich und ein Wiederherstellungsdialog stehen noch aus.

Die [Nexus-Richtlinie zur API-Nutzung](https://help.nexusmods.com/article/114-api-acceptable-use-policy) gestattet persönliche Schlüssel für private Nutzung und einen begrenzten Testkreis. Für eine öffentliche Anwendung muss das Projektteam mit einem Test-Build den Nexus-Support zur Registrierung kontaktieren. Die Anmeldung per Single Sign-on (SSO) ist optional. Vor einer öffentlichen Veröffentlichung ist auch die Lizenzierung zu klären.
