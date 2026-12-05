namespace VirtualDiskInspector.App;

/// <summary>One bundled third-party component with its license text (shown in the About window).</summary>
internal sealed record ThirdPartyComponent(string Name, string Version, string License, string Copyright, string Url, string Purpose)
{
    /// <summary>License text with paragraphs reflowed, so it wraps nicely in the text box.</summary>
    public string LicenseText => Reflow(License switch
    {
        "BSD-3-Clause" => Licenses.Bsd3(Copyright),
        _ => Licenses.Mit(Copyright),
    });

    private static string Reflow(string text) =>
        string.Join("\n\n", text.Replace("\r", "").Split("\n\n")
            .Select(p => System.Text.RegularExpressions.Regex.Replace(p.Trim(), @"\s*\n\s*", " ")));

    public string Header => $"{Name} {Version}";
}

internal static class Licenses
{
    public static readonly ThirdPartyComponent[] Components =
    [
        new("DiscUtils (LTRData fork)", "1.0.92", "MIT",
            "Copyright (c) 2008-2011 Kenneth Bell, Copyright (c) 2014 Quamotion, Copyright (c) LordMike, Copyright (c) Olof Lagerkvist, LTR Data",
            "https://github.com/LTRData/DiscUtils", "Disk-Formate, LVM und Dateisysteme"),
        new("LTRData.Extensions", "1.0.24", "MIT", "Copyright (c) 2011 - 2026, Olof Lagerkvist, LTR Data",
            "https://github.com/LTRData/Library", "Hilfsbibliothek von DiscUtils"),
        new("AvalonEdit", "6.3.1.120", "MIT", "Copyright (c) 2000-2025 AlphaSierraPapa for the SharpDevelop Team",
            "https://github.com/icsharpcode/AvalonEdit", "Textvorschau mit Syntax-Hervorhebung"),
        new("ZstdSharp", "0.9.1", "MIT", "Copyright (c) Oleg Stepanischev 2026",
            "https://github.com/oleg-st/ZstdSharp", "Zstandard-Dekompression (Btrfs, SquashFS)"),
        new("lzo.net", "0.0.6", "MIT", "Copyright (c) 2017 Bianco Veigel",
            "https://github.com/zivillian/lzo.net", "LZO-Dekompression (Btrfs, SquashFS)"),
        new("LzfseSharp", "2.0.0", "BSD-3-Clause", "Copyright (c) 2015-2016, Apple Inc. All rights reserved. C# port by Erik White, 2026",
            "https://github.com/Erik-White/LzfseSharp", "LZFSE-Dekompression (DMG)"),
        new(".NET Runtime und WPF", "10.0", "MIT", "Copyright (c) .NET Foundation and Contributors",
            "https://github.com/dotnet/runtime", "Laufzeitumgebung und Oberfläche (inkl. Fluent-Design)"),
    ];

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
