namespace VirtualDiskInspector.Core.About;

/// <summary>One bundled third-party component with its license text (shown in the About window).</summary>
public sealed record ThirdPartyComponent(string Name, string Version, string License, string Copyright, string Url, string PurposeKey)
{
    public string Purpose => Localization.Loc.T(PurposeKey);

    /// <summary>License text with paragraphs reflowed, so it wraps nicely in the text box.</summary>
    public string LicenseText => Reflow(License switch
    {
        "BSD-3-Clause" => Licenses.Bsd3(Copyright),
        "OFL-1.1" => Licenses.Ofl(Copyright),
        "Apache-2.0" => Copyright + "\n\n" + Licenses.Embedded("Apache-2.0"),
        "Bitstream-Vera" => Licenses.Embedded("Bitstream-Vera"),
        _ => Licenses.Mit(Copyright),
    });

    private static string Reflow(string text) =>
        string.Join("\n\n", text.Replace("\r", "").Split("\n\n")
            .Select(p => System.Text.RegularExpressions.Regex.Replace(p.Trim(), @"\s*\n\s*", " ")));

    public string Header => $"{Name} {Version}";
}

public static class Licenses
{
    public const string ProjectUrl = "https://github.com/NIXschool/virtualdisk-inspector";

    /// <summary>VirtualDisk Inspector itself – shown first in the About window.</summary>
    public static readonly ThirdPartyComponent Self = new("VirtualDisk Inspector", AppInfo.Version, "MIT",
        "Copyright (c) 2026 David Moes, Gerard Grommek / NIXschool.com", ProjectUrl, "about.thisApp");

    public static readonly ThirdPartyComponent[] Shared =
    [
        new("Konscious.Security.Cryptography (Argon2, Blake2)", "1.3.1", "MIT", "Copyright (c) 2024 Keef Aragon",
            "https://github.com/kmaragon/Konscious.Security.Cryptography", "tp.argon2"),
        new("DiscUtils (LTRData fork)", "1.0.92", "MIT",
            "Copyright (c) 2008-2011 Kenneth Bell, Copyright (c) 2014 Quamotion, Copyright (c) LordMike, Copyright (c) Olof Lagerkvist, LTR Data",
            "https://github.com/LTRData/DiscUtils", "tp.discutils"),
        new("LTRData.Extensions", "1.0.24", "MIT", "Copyright (c) 2011 - 2026, Olof Lagerkvist, LTR Data",
            "https://github.com/LTRData/Library", "tp.ltrdata"),
        new("ZstdSharp", "0.9.1", "MIT", "Copyright (c) Oleg Stepanischev 2026",
            "https://github.com/oleg-st/ZstdSharp", "tp.zstd"),
        new("lzo.net", "0.0.6", "MIT", "Copyright (c) 2017 Bianco Veigel",
            "https://github.com/zivillian/lzo.net", "tp.lzo"),
        new("SharpCompress", "0.50.12", "MIT", "Copyright (c) 2014 Adam Hathcock\nCopyright (c) 2000 - 2011 The Legion Of The Bouncy Castle (http://www.bouncycastle.org)",
            "https://github.com/adamhathcock/sharpcompress", "tp.sharpcompress"),
        new("DiffPlex", "1.7.2", "Apache-2.0", "Copyright (c) Matthew Manela and contributors",
            "https://github.com/mmanela/diffplex", "tp.diffplex"),
        new("PDFsharp & MigraDoc", "6.2.4", "MIT", "Copyright (c) 2001-2025 empira Software GmbH, Troisdorf (Cologne Area), Germany",
            "https://github.com/empira/PDFsharp", "tp.pdfsharp"),
        new("DejaVu Sans (font)", "2.37", "Bitstream-Vera", "Copyright (c) 2003 by Bitstream, Inc.; DejaVu changes are in public domain",
            "https://dejavu-fonts.github.io", "tp.dejavu"),
        new("LzfseSharp", "2.0.0", "BSD-3-Clause", "Copyright (c) 2015-2016, Apple Inc. All rights reserved. C# port by Erik White, 2026",
            "https://github.com/Erik-White/LzfseSharp", "tp.lzfse"),
    ];

    /// <summary>Components only in the Windows (WPF) build.</summary>
    public static readonly ThirdPartyComponent[] Windows =
    [
        new("AvalonEdit", "6.3.1.120", "MIT", "Copyright (c) 2000-2025 AlphaSierraPapa for the SharpDevelop Team",
            "https://github.com/icsharpcode/AvalonEdit", "tp.avalonedit"),
        new(".NET Runtime und WPF", "10.0", "MIT", "Copyright (c) .NET Foundation and Contributors",
            "https://github.com/dotnet/runtime", "tp.dotnet"),
    ];

    /// <summary>Components only in the Linux (Avalonia) build.</summary>
    public static readonly ThirdPartyComponent[] Linux =
    [
        new("Avalonia", "12.2", "MIT", "Copyright (c) AvaloniaUI OÜ and contributors",
            "https://github.com/AvaloniaUI/Avalonia", "tp.avalonia"),
        new("Avalonia.Controls.DataGrid", "12.1", "MIT", "Copyright (c) AvaloniaUI OÜ and contributors",
            "https://github.com/AvaloniaUI/Avalonia.Controls.DataGrid", "tp.datagrid"),
        new("AvaloniaEdit", "12.0", "MIT", "Copyright (c) AvaloniaUI OÜ, AlphaSierraPapa for the SharpDevelop Team and contributors",
            "https://github.com/AvaloniaUI/AvaloniaEdit", "tp.avalonedit"),
        new("SkiaSharp / HarfBuzzSharp", "3.x / 8.x", "MIT", "Copyright (c) 2015-2016 Xamarin, Inc., Copyright (c) 2017-2018 Microsoft Corporation",
            "https://github.com/mono/SkiaSharp", "tp.skia"),
        new("Tmds.DBus", "0.x", "MIT", "Copyright (c) 2017 Tom Deseyn",
            "https://github.com/tmds/Tmds.DBus", "tp.dbus"),
        new("Inter (font)", "4.x", "OFL-1.1", "Copyright (c) 2016 The Inter Project Authors",
            "https://github.com/rsms/inter", "tp.inter"),
        new(".NET Runtime", "10.0", "MIT", "Copyright (c) .NET Foundation and Contributors",
            "https://github.com/dotnet/runtime", "tp.dotnetLinux"),
    ];

    /// <summary>License texts shipped as embedded resources (Assets/Licenses/*.txt).</summary>
    public static string Embedded(string name)
    {
        using var s = typeof(Licenses).Assembly.GetManifestResourceStream($"Licenses.{name}.txt");
        return s == null ? name : new StreamReader(s).ReadToEnd();
    }

    public static string Mit(string copyright) => $"""
        MIT License

        {copyright}

        Permission is hereby granted, free of charge, to any person obtaining a copy
        of this software and associated documentation files (the "Software"), to deal
        in the Software without restriction, including without limitation the rights
        to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
        copies of the Software, and to permit persons to whom the Software is
        furnished to do so, subject to the following conditions:

        The above copyright notice and this permission notice shall be included in all
        copies or substantial portions of the Software.

        THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
        IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
        FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
        AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
        LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
        OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
        SOFTWARE.
        """;

    public static string Ofl(string copyright) => $"""
        SIL Open Font License, Version 1.1

        {copyright}

        This Font Software is licensed under the SIL Open Font License, Version 1.1. The font may be used, studied, modified and redistributed freely as long as it is not sold by itself. The font, including any derivative works, can be bundled, embedded, redistributed and/or sold with any software provided that any reserved names are not used by derivative works. The font and derivatives, however, cannot be released under any other type of license.

        Full license text: https://openfontlicense.org/open-font-license-official-text/

        THE FONT SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT OF COPYRIGHT, PATENT, TRADEMARK, OR OTHER RIGHT.
        """;

    public static string Bsd3(string copyright) => $"""
        BSD 3-Clause License

        {copyright}

        Redistribution and use in source and binary forms, with or without modification,
        are permitted provided that the following conditions are met:

        1.  Redistributions of source code must retain the above copyright notice,
            this list of conditions and the following disclaimer.

        2.  Redistributions in binary form must reproduce the above copyright notice,
            this list of conditions and the following disclaimer in the documentation
            and/or other materials provided with the distribution.

        3.  Neither the name of the copyright holder(s) nor the names of any contributors
            may be used to endorse or promote products derived from this software without
            specific prior written permission.

        THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY
        EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES
        OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT
        SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT,
        INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED
        TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR
        BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN
        CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING
        IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY
        OF SUCH DAMAGE.
        """;
}
