# Rasterpunkte (C# / .NET 10 / Avalonia)

Native macOS-App zum Markieren von Punkten in einem Gitterraster – mit zwei Modi:

- **Bearbeiten** – jeder Punkt kann frei gesetzt und gelöscht werden (Klicken, Ziehen malt eine Spur).
- **Spiel** – nur setzen, nie löschen. Ein Punkt ist erlaubt, wenn er eine Reihe aus 5 aufeinanderfolgenden
  Gitterpunkten (waagrecht, senkrecht oder 45° diagonal) vervollständigt, von denen genau 4 schon gesetzt sind.
  Die fünf Punkte werden mit einer Linie verbunden. Linien dürfen sich nicht überlappen – nur ein
  gemeinsamer Endpunkt ist erlaubt (Regel von *Morpion Solitaire / Join Five*). Diese Regel ist fest eingestellt.

## Voraussetzung

.NET 10 SDK: <https://dotnet.microsoft.com/download/dotnet/10.0>
(oder `brew install --cask dotnet-sdk`). Prüfen mit `dotnet --version`.

## Starten

```bash
cd Rasterpunkte
dotnet run
```

## Als richtige Mac-App bauen

```bash
./make-app.sh
cp -R build/Rasterpunkte.app /Applications/
```

Die App ist eigenständig (enthält .NET) und ad-hoc signiert. Beim ersten Start ggf. Rechtsklick → „Öffnen“.

## Bedienung

| Aktion | Bearbeiten | Spiel |
|---|---|---|
| Klick | Punkt setzen / entfernen | Punkt setzen, falls erlaubt |
| Ziehen | Spur malen | – |
| ⌥-, ctrl- oder Rechtsklick | radieren | – |
| Mehrere mögliche Linien | – | nummeriert: Linie anklicken oder Zahl drücken, Esc bricht ab |
| ⌘Z / ⇧⌘Z | Rückgängig / Wiederholen | gesperrt |
| Tasten 1–5 | Farbe wählen | Farbe wählen |
| Pinch / ⌘ + Scrollen | Zoom | Zoom |

Export: JSON in die Zwischenablage oder als Datei, Raster als PNG (Retina-Auflösung).
Import: JSON im eigenen Exportformat (Punkte und Linien) – einfügen oder als Datei öffnen.
Der Zustand wird automatisch in `~/Library/Application Support/Rasterpunkte/state.json` gespeichert.

## Aufbau

| Datei | Inhalt |
|---|---|
| `Board.cs` | Punkte, Linien, Spielregeln, Rückgängig/Wiederholen – ohne UI-Abhängigkeit |
| `GridCanvas.cs` | Zeichnen des Rasters, Maus-/Trackpad-Eingabe |
| `MainWindow.cs` | Fenster, Werkzeugleiste, Seitenleiste, Export/Import |
| `Settings.cs` | Einstellungen und Farbpalette |
| `Storage.cs` | Automatisches Speichern, JSON-Export und -Import |
