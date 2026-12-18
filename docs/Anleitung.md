# MechBay · Anleitung

[Zurück zur Übersicht](../README.md) · [English guide](Guide.md)

## Schnellstart

1. **MechBay starten.** Lade MechBay für Windows unter [Releases](https://github.com/b0rnkilla/MechBay/releases) herunter. Falls du eine ZIP-Datei bekommst, entpacke sie zuerst. Starte dann `MechBay.exe`.
2. **Spiel auswählen.** Klicke in den Einstellungen auf **MechWarrior.exe auswählen …** und öffne die Datei im Spielordner.
3. **Nexus verbinden.** Kopiere deinen [persönlichen API-Key](https://www.nexusmods.com/settings/api-keys) ins Feld **Persönlicher Nexus-API-Key** und klicke auf **Übernehmen**.
4. **Mods zuordnen.** Wähle eine installierte Mod und klicke auf **Nexus-Datei zuordnen**. Für eine neue Mod klickst du auf **Mod hinzufügen**.
5. **Updates prüfen.** Klicke auf **Updates prüfen**. Bei aktivierter Startprüfung macht MechBay das künftig automatisch.

Oben rechts kannst du zwischen Deutsch und Englisch wechseln. Das Zahnrad öffnet die Einstellungen.

## Wo finde ich das Spiel und den API-Key?

**Spielordner.** Bei Steam liegt `MechWarrior.exe` meist unter `…\Steam\steamapps\common\MechWarrior 5 Mercenaries`. MechBay erkennt den Ordner anhand der Datei. Der Unterordner `MW5Mercs\Mods` muss vorhanden sein.

**Nexus.** Melde dich mit deinem kostenlosen Konto bei [Nexus Mods](https://www.nexusmods.com/settings/api-keys) an. Scrolle zu **Personal API Key**, erstelle bei Bedarf einen Schlüssel und kopiere ihn. MechBay speichert ihn verschlüsselt für dein Windows-Konto. Gib ihn niemals weiter. Du brauchst **kein Premium**.

Der persönliche Schlüssel ist laut [Nexus-Richtlinie](https://help.nexusmods.com/article/114-api-acceptable-use-policy) für private Nutzung und Tests vorgesehen.

## Welche Datei wähle ich aus?

Füge den Nexus-Link ein oder ergänze die ID hinter `/mods/`. Klicke auf **Dateien laden** und wähle die passende Hauptdatei oder optionale Datei.

- **Schon installiert?** Wähle genau deine Version, bei Bedarf über **Frühere Versionen anzeigen**. Bestätige die Übereinstimmung und klicke auf **Verknüpfen**.
- **Neue Mod oder Update?** Klicke auf **Zur Warteschlange hinzufügen**. **Vorgemerkt** bedeutet, dass der Download noch aussteht.

## Wie installiere ich Mods?

**Selbst installieren.** Bleib im Lesemodus, wähle auf Nexus **Manual download** und folge der Modanleitung. Aktualisiere anschließend die Zuordnung in MechBay.

**Über MechBay installieren.** Schließe MW5. Aktiviere in den Einstellungen **Änderungen im Spielordner für diese Sitzung erlauben** und klicke auf **Übernehmen**. Wähle unter **Downloads** die Datei und klicke auf **Download bestätigen**.

- **Archiv schon heruntergeladen?** Klicke auf **Archiv auswählen …** und öffne die Datei.
- **Direkt von Nexus?** Wähle vorher in den Einstellungen **nxm:// für MechBay aktivieren**. Windows öffnet solche Downloadlinks dann für alle Spiele mit MechBay, auch nach dieser Sitzung. Klicke auf **Auf Nexus öffnen** und lass den MechBay-Dialog offen. Wähle im Browser bei der passenden Datei **Mod manager download** und bestätige die Nachfrage.

Prüfe Version und Zielordner und klicke auf **Installieren**. Aktiviere die Mod bei Bedarf. Beim nächsten Start ist MechBay wieder im Lesemodus.

## Ladereihenfolge und Koop

Ziehe mit Schreibfreigabe eine Mod nach oben, um ihre Priorität zu erhöhen. Prüfe die **Konflikte** und klicke auf **Übernehmen**. Unter **Profile** kannst du deine `.mw5profile`-Datei exportieren und mit deiner Lanze teilen. Die Mods selbst lädt jeder separat herunter.
