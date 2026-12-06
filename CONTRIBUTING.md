# Contributing

**English** · [Deutsch](#mitwirken)

Thanks for your interest in VirtualDisk Inspector! Bug reports, ideas, translations and pull requests are welcome.

## Reporting bugs and ideas

- Use the issue templates (*Bug report* / *Feature request*). For a bug, please include version, OS, image format
  (e.g. VMDK streamOptimized, VHDX), file system and – if possible – the output of `vdinspect info <image>`.
- **Never attach disk images that contain private data**, and never post passphrases or keys.
- Security problems: please report privately, see [SECURITY.md](SECURITY.md).

## Development setup

- .NET 10 SDK (Linux/WSL or Windows). Optional for packaging: `makensis` (NSIS), `dpkg-deb`, `appimagetool`.
- `./build.sh` builds everything into `dist/`. During development: `dotnet build src/Cli`, `src/App` (Windows/WPF) or
  `src/Desktop` (Linux/Avalonia).
- Structure: `src/Core` (shared logic, cross-platform), `src/Cli`, `src/App` (WPF), `src/Desktop` (Avalonia), `installer/`.

## Guidelines

- **Code comments and documentation in code are written in English.** User-facing texts go into
  `src/Core/Localization/Strings.cs` – one row per text with all six languages (en, de, fr, es, it, el); never hard-code
  UI strings.
- Shared behaviour belongs in `src/Core`, so both front ends and the CLI stay in sync. Changes to one GUI usually need the
  equivalent change in the other.
- The image is opened **read-only** – no code path may write to it.
- Cryptography: only add ciphers/KDFs together with test volumes created by the reference tool (e.g. `cryptsetup`).
- Keep commits focused and messages descriptive (imperative subject line, details in the body).

## Testing

- CLI: `vdinspect info|ls|cat|find|extract` against real images.
- GUI: the screenshot hook renders without user interaction, e.g.
  `VirtualDiskInspector.exe --screenshot out.png <image> --nav /etc --select hosts --lang de --theme dark`
  (Linux: `xvfb-run virtualdisk-inspector --screenshot …`).
- Please describe in the pull request what you tested and on which platform.

## Pull requests

1. Fork, create a branch, make your change.
2. Make sure `dotnet build` succeeds for the affected projects and nothing regresses.
3. Open the pull request using the template.

By contributing you agree that your contributions are licensed under the [MIT License](LICENSE).

---

## Mitwirken

Danke für dein Interesse! Fehlermeldungen, Ideen, Übersetzungen und Pull Requests sind willkommen.

- **Fehler/Ideen:** bitte die Issue-Vorlagen nutzen und Version, Betriebssystem, Image-Format, Dateisystem und nach
  Möglichkeit die Ausgabe von `vdinspect info <image>` angeben. **Keine Images mit privaten Daten anhängen und niemals
  Passwörter oder Schlüssel posten.** Sicherheitsprobleme bitte vertraulich melden, siehe [SECURITY.md](SECURITY.md).
- **Entwicklung:** .NET 10 SDK; `./build.sh` baut alles nach `dist/`. Gemeinsame Logik gehört nach `src/Core`, damit beide
  Oberflächen und die Kommandozeile gleich bleiben.
- **Regeln:** Code-Kommentare auf Englisch; Texte der Oberfläche ausschließlich über `src/Core/Localization/Strings.cs`
  in allen sechs Sprachen. Das Image wird nur gelesen – kein Code darf darauf schreiben. Neue Verschlüsselungsverfahren
  nur zusammen mit Test-Volumes aus dem Referenzwerkzeug.
- **Testen:** CLI gegen echte Images; Oberfläche über den Screenshot-Modus (siehe oben). Im Pull Request bitte angeben,
  was auf welcher Plattform getestet wurde.

Mit einem Beitrag stimmst du zu, dass er unter der [MIT-Lizenz](LICENSE) steht.
