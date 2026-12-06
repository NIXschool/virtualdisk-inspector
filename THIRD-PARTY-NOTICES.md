# Third-party notices

VirtualDisk Inspector – an idea by David Moes & Gerard Grommek · [NIXschool.com](https://nixschool.com) · info@nixschool.com – licensed under the [MIT License](LICENSE).

The application bundles the following third-party components (full license texts are also shown in the app under *Info & Lizenzen*, F1):

| Component | Version | License | Copyright | Used for |
|---|---|---|---|---|
| [DiscUtils (LTRData fork)](https://github.com/LTRData/DiscUtils) | 1.0.92 | MIT | (c) 2008-2011 Kenneth Bell, (c) 2014 Quamotion, (c) LordMike, (c) Olof Lagerkvist, LTR Data | disk formats, LVM, file systems |
| [LTRData.Extensions](https://github.com/LTRData/Library) | 1.0.24 | MIT | (c) 2011-2026 Olof Lagerkvist, LTR Data | DiscUtils helper library |
| [AvalonEdit](https://github.com/icsharpcode/AvalonEdit) | 6.3.1.120 | MIT | (c) 2000-2025 AlphaSierraPapa for the SharpDevelop Team | text preview, syntax highlighting |
| [Konscious.Security.Cryptography](https://github.com/kmaragon/Konscious.Security.Cryptography) (Argon2, Blake2) | 1.3.1 | MIT | (c) 2024 Keef Aragon | Argon2 key derivation (LUKS2) |
| [ZstdSharp](https://github.com/oleg-st/ZstdSharp) | 0.9.1 | MIT | (c) Oleg Stepanischev | Zstandard decompression |
| [lzo.net](https://github.com/zivillian/lzo.net) | 0.0.6 | MIT | (c) 2017 Bianco Veigel | LZO decompression |
| [SharpCompress](https://github.com/adamhathcock/sharpcompress) | 0.50.12 | MIT | (c) 2014 Adam Hathcock; contains code (c) 2000-2011 The Legion of the Bouncy Castle (MIT) | ZIP, 7z, RAR, TAR, gzip/bzip2/xz archives |
| [DiffPlex](https://github.com/mmanela/diffplex) | 1.7.2 | Apache-2.0 | (c) Matthew Manela and contributors | line comparison of text files (comparison mode) |
| [PDFsharp & MigraDoc](https://github.com/empira/PDFsharp) | 6.2.4 | MIT | (c) 2001-2025 empira Software GmbH | PDF reports |
| [DejaVu Sans](https://dejavu-fonts.github.io) (font) | 2.37 | Bitstream Vera (DejaVu changes public domain) | (c) 2003 Bitstream, Inc. | font embedded in PDF reports |
| [LzfseSharp](https://github.com/Erik-White/LzfseSharp) | 2.0.0 | BSD-3-Clause | (c) 2015-2016 Apple Inc.; C# port by Erik White | LZFSE decompression (DMG) |
| [.NET runtime / WPF](https://github.com/dotnet) | 10.0 | MIT | (c) .NET Foundation and Contributors | runtime and UI (Windows) |

Additionally in the Linux build:

| Component | Version | License | Copyright | Used for |
|---|---|---|---|---|
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) | 12.2 | MIT | (c) AvaloniaUI OÜ and contributors | cross-platform UI |
| [Avalonia.Controls.DataGrid](https://github.com/AvaloniaUI/Avalonia.Controls.DataGrid) | 12.1 | MIT | (c) AvaloniaUI OÜ and contributors | file list |
| [AvaloniaEdit](https://github.com/AvaloniaUI/AvaloniaEdit) | 12.0 | MIT | (c) AvaloniaUI OÜ, AlphaSierraPapa and contributors | text preview |
| [SkiaSharp / HarfBuzzSharp](https://github.com/mono/SkiaSharp) | 3.x / 8.x | MIT | (c) Xamarin Inc., Microsoft Corporation | rendering |
| [Tmds.DBus](https://github.com/tmds/Tmds.DBus) | 0.x | MIT | (c) Tom Deseyn | desktop integration |
| [Inter](https://github.com/rsms/inter) (font) | 4.x | OFL-1.1 | (c) The Inter Project Authors | UI font |
| [.NET runtime](https://github.com/dotnet/runtime) | 10.0 | MIT | (c) .NET Foundation and Contributors | runtime |

The installer is built with [NSIS](https://nsis.sourceforge.io) (zlib/libpng license); NSIS is not part of the installed application.
Icons: Windows uses the Segoe Fluent Icons / Segoe MDL2 Assets fonts that ship with Windows (not redistributed); the Linux build uses own vector icons.
