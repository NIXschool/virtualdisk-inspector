# Accessibility

**English** · [Deutsch](#barrierefreiheit)

We want VirtualDisk Inspector to be usable for as many people as possible.

## What is supported

- **Keyboard:** all main functions are reachable without a mouse – Ctrl+O open, Ctrl+L path field, Ctrl+F search,
  Ctrl+E extract, Enter open, Backspace / Alt+↑ parent folder, Alt+←/→ back/forward, F5 refresh, F1 info, Esc cancel.
  Lists, tree and dialogs follow the standard tab order.
- **Appearance:** light and dark mode (or following the system); display scaling is respected (per-monitor DPI on Windows).
- **Languages:** English, German, French, Spanish, Italian and Greek.
- **Screen readers:** standard controls of WPF (Windows) and Avalonia (Linux) expose names and roles to UI Automation /
  AT-SPI; status messages appear in the status bar.

## Known limitations

- Some toolbar buttons are icon-only; their meaning is available as tooltip, but not every screen reader announces it.
- Image previews have no text alternative beyond file name and dimensions.
- Windows high-contrast themes are not specifically optimised yet, and the separate Windows “Make text bigger” setting is not applied (font sizes are fixed; display scaling works).
- On Linux, screen reader support depends on the desktop environment's AT-SPI support for Avalonia applications.

## Feedback

If you encounter a barrier, please open an issue or write to **info@nixschool.com**. Please describe the platform,
assistive technology (and version) and what you were trying to do.

---

## Barrierefreiheit

VirtualDisk Inspector soll für möglichst viele Menschen nutzbar sein.

- **Tastatur:** alle Hauptfunktionen ohne Maus – Strg+O Öffnen, Strg+L Pfadfeld, Strg+F Suche, Strg+E Entpacken, Enter
  Öffnen, Rücktaste / Alt+↑ übergeordneter Ordner, Alt+←/→ zurück/vor, F5 aktualisieren, F1 Info, Esc abbrechen.
- **Darstellung:** hell, dunkel oder automatisch; die Anzeigeskalierung des Systems wird berücksichtigt.
- **Sprachen:** Englisch, Deutsch, Französisch, Spanisch, Italienisch, Griechisch.
- **Screenreader:** die Standard-Steuerelemente von WPF und Avalonia stellen Namen und Rollen über UI Automation bzw.
  AT-SPI bereit.

**Bekannte Einschränkungen:** einige Schaltflächen zeigen nur ein Symbol (Bedeutung als Tooltip); Bildvorschauen haben
keine Textalternative außer Name und Abmessungen; Windows-Kontrastdesigns sind noch nicht eigens optimiert und die Windows-Einstellung „Text vergrößern“ wird nicht übernommen (feste Schriftgrößen; die Anzeigeskalierung funktioniert); unter Linux
hängt die Screenreader-Unterstützung von der Desktop-Umgebung ab.

Barrieren bitte als Issue oder an **info@nixschool.com** melden – mit Plattform, Hilfstechnologie und Beschreibung.
