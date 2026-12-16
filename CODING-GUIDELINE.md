# Coding Guideline für MechBay

## Grundsätze

Bevorzuge eine konkrete, gut verständliche Lösung. Führe zusätzliche Projekte, Ordner, Frameworks, Basisklassen, Interfaces oder Factories erst bei einem nachvollziehbaren Nutzen ein. Vermeide komplexe LINQ-Ketten und globale Hilfskonstruktionen.

## Sprache und Namen

- Verwende englische Bezeichner. Schreibe Kommentare und XML-Dokumentation auf Deutsch.
- Verwende `PascalCase` für Typen, Methoden und Properties sowie `_camelCase` für private Felder. Interfaces beginnen mit `I`, Konstanten stehen in `ALL_CAPS`.
- Verwende deutsche und englische Ressourcen aus `MechBay/Resources/Strings.json` für die Oberfläche.

## Kommentare und Formatierung

- Kommentiere nicht offensichtliche Entscheidungen. Verwende Summaries für Klassen, Felder, Properties, Methoden, Enums, Services und Events. Bei privaten Methoden ist das nur für nicht offensichtliches Verhalten nötig.
- Halte kurze Summaries einzeilig, etwa `/// <summary> Prüft verfügbare Dateiversionen. </summary>`. Mehrzeilige Summaries können mit `<br/>` gegliedert werden.
- Nutze `param`, `returns` und `exception` für zusätzliche Informationen zu Einschränkungen, Nebenwirkungen, Statuswerten und relevanten Fehlerzuständen.
- Gliedere größere Klassen bei Bedarf mit `#region` in Fields, Properties, Constructor, Methods und Events. Verwende eine Leerzeile nach dem Beginn, vor dem Ende und zwischen Regions. Leere Regions entfallen. Private Elemente stehen möglichst vor öffentlichen.
- Halte verständliche Anweisungen auf einer Zeile. Gliedere längere Ausdrücke und Parameterlisten nach ihrer Bedeutung. Vermeide Umbrüche allein wegen der Zeilenlänge.
- Verwende für einfache einzelne Ausdrücke `=>`. Einzelne Anweisungen in einfachen Bedingungen kommen ohne geschweifte Klammern aus.

## C# und WPF

- Nutze File Scoped Namespaces, Nullable Reference Types, passende Collection Expressions und verständliches Pattern Matching. Begründe den Einsatz von `!` durch eine erkennbare Invariante.
- Bevorzuge Primary Constructors für einfache Übergabe von Werten und Abhängigkeiten. Nutze klassische Konstruktoren für aufwendigere Initialisierung.
- Asynchrone Methoden enden mit `Async`. Verwende `async void` nur für Ereignishandler. Vermeide blockierende Zugriffe auf Tasks.
- Exceptions behandeln technische Fehler und unerwartete Zustände. Für normale Eingabeprüfungen eignen sich Rückgabewerte.
- Trenne WPF-Darstellung, Bedienungsabläufe, Nexus-Zugriffe, lokale Zustandsverwaltung und Installationslogik. Zugriff auf UI-Elemente bleibt im UI-Thread.
- Bewahre unbekannte MW5-Metadaten. Installationen benötigen eine ausdrückliche Bestätigung und eine Sicherung. Verwende für Tests ausschließlich synthetische Installationen.
- Schreibe keine Schlüssel, Tokens, signierten Downloadlinks, Modarchive oder Benutzerdaten ins Repository oder in Protokolle.
