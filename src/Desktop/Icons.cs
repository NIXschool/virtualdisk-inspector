using Avalonia.Media;

namespace VirtualDiskInspector.Desktop;

/// <summary>Own 24×24 vector icons (the Segoe icon fonts used on Windows are not available on Linux).</summary>
public static class Icons
{
    private static Geometry G(string data) => StreamGeometry.Parse(data);

    public static readonly Geometry Open = G("M3 6.5A2.5 2.5 0 0 1 5.5 4h4.2l2 2h6.8A2.5 2.5 0 0 1 21 8.5V9H7.6a2 2 0 0 0-1.9 1.4L3 18.5z M6.8 11.2a1 1 0 0 1 .9-.7h13.9a.8.8 0 0 1 .8 1l-2.2 7.1a2 2 0 0 1-1.9 1.4H4.2a.8.8 0 0 1-.8-1z");
    public static readonly Geometry Folder = G("M3 6.5A2.5 2.5 0 0 1 5.5 4h4.3l2.2 2.2h6.5A2.5 2.5 0 0 1 21 8.7v8.8a2.5 2.5 0 0 1-2.5 2.5h-13A2.5 2.5 0 0 1 3 17.5z");
    public static readonly Geometry File = G("F0 M6.5 2h7.8L20 7.7v12.8a1.5 1.5 0 0 1-1.5 1.5h-12A1.5 1.5 0 0 1 5 20.5v-17A1.5 1.5 0 0 1 6.5 2z M13.5 3.4v5.1h5.1z");
    public static readonly Geometry Text = G("F0 M6.5 2h7.8L20 7.7v12.8a1.5 1.5 0 0 1-1.5 1.5h-12A1.5 1.5 0 0 1 5 20.5v-17A1.5 1.5 0 0 1 6.5 2z M8 11h8v1.4H8z M8 14h8v1.4H8z M8 17h5.5v1.4H8z");
    public static readonly Geometry Code = G("F0 M6.5 2h7.8L20 7.7v12.8a1.5 1.5 0 0 1-1.5 1.5h-12A1.5 1.5 0 0 1 5 20.5v-17A1.5 1.5 0 0 1 6.5 2z M10.3 11.2 8 13.5l2.3 2.3-1 1L6 13.5l3.3-3.3z M13.7 11.2l2.3 2.3-2.3 2.3 1 1 3.3-3.3-3.3-3.3z");
    public static readonly Geometry Picture = G("F0 M4.5 4h15A1.5 1.5 0 0 1 21 5.5v13a1.5 1.5 0 0 1-1.5 1.5h-15A1.5 1.5 0 0 1 3 18.5v-13A1.5 1.5 0 0 1 4.5 4z M5.5 17h13l-4-5.5-3 4-2-2.5z M8.5 7.5a1.5 1.5 0 1 0 0 3a1.5 1.5 0 1 0 0-3z");
    public static readonly Geometry Archive = G("F0 M6.5 2h11A1.5 1.5 0 0 1 19 3.5v17a1.5 1.5 0 0 1-1.5 1.5h-11A1.5 1.5 0 0 1 5 20.5v-17A1.5 1.5 0 0 1 6.5 2z M11 3.5h2V5h-2z M11 6.5h2V8h-2z M11 9.5h2V11h-2z M10 12.5h4v4.5h-4z");
    public static readonly Geometry Disk = G("F0 M4 5.5A2.5 2.5 0 0 1 6.5 3h11A2.5 2.5 0 0 1 20 5.5v13a2.5 2.5 0 0 1-2.5 2.5h-11A2.5 2.5 0 0 1 4 18.5z M6.5 16h8v1.6h-8z M16.3 16.8a.9.9 0 1 0 0 .01z");
    public static readonly Geometry Volume = G("F0 M5 6h14a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2z M5.5 11.3h7v1.4h-7z M16.5 11a1 1 0 1 0 0 2a1 1 0 1 0 0-2z");
    public static readonly Geometry Package = G("M12 2 21 6.5v11L12 22l-9-4.5v-11z M12 4.2 5.6 7.4 12 10.6l6.4-3.2z");
    public static readonly Geometry Lock = G("F0 M7 10V7.5a5 5 0 0 1 10 0V10h1a1.5 1.5 0 0 1 1.5 1.5v8A1.5 1.5 0 0 1 18 21H6a1.5 1.5 0 0 1-1.5-1.5v-8A1.5 1.5 0 0 1 6 10z M9 10h6V7.5a3 3 0 0 0-6 0z");
    public static readonly Geometry Unlocked = G("F0 M7 10V7.5a5 5 0 0 1 9.6-2l-1.8.9A3 3 0 0 0 9 7.5V10h9a1.5 1.5 0 0 1 1.5 1.5v8A1.5 1.5 0 0 1 18 21H6a1.5 1.5 0 0 1-1.5-1.5v-8A1.5 1.5 0 0 1 6 10z M11 14h2v4h-2z");
    public static readonly Geometry Link = G("M10 7H7a5 5 0 0 0 0 10h3v-2H7a3 3 0 0 1 0-6h3z M14 7h3a5 5 0 0 1 0 10h-3v-2h3a3 3 0 0 0 0-6h-3z M8 11h8v2H8z");
    public static readonly Geometry Warning = G("F0 M12 2.5 22.5 21h-21z M11 9h2v6h-2z M11 16.5h2v2h-2z");
    public static readonly Geometry Device = G("F0 M7 7h10v10H7z M9.5 9.5h5v5h-5z M9 3h2v3H9z M13 3h2v3h-2z M9 18h2v3H9z M13 18h2v3h-2z M3 9h3v2H3z M3 13h3v2H3z M18 9h3v2h-3z M18 13h3v2h-3z");
    public static readonly Geometry Music = G("M9 4h11v12.5a3 3 0 1 1-2-2.83V8h-7v10.5a3 3 0 1 1-2-2.83z");
    public static readonly Geometry Video = G("M4.5 5h11A1.5 1.5 0 0 1 17 6.5V9l4-2.5v11L17 15v2.5a1.5 1.5 0 0 1-1.5 1.5h-11A1.5 1.5 0 0 1 3 17.5v-11A1.5 1.5 0 0 1 4.5 5z");
    public static readonly Geometry Terminal = G("F0 M4.5 4h15A1.5 1.5 0 0 1 21 5.5v13a1.5 1.5 0 0 1-1.5 1.5h-15A1.5 1.5 0 0 1 3 18.5v-13A1.5 1.5 0 0 1 4.5 4z M6 9.2l1-1 3.8 3.8L7 15.8l-1-1 2.8-2.8z M12 14.5h6V16h-6z");
    public static readonly Geometry Back = G("M20 11H7.8l5.6-5.6L12 4l-8 8 8 8 1.4-1.4L7.8 13H20z");
    public static readonly Geometry Forward = G("M4 11h12.2l-5.6-5.6L12 4l8 8-8 8-1.4-1.4 5.6-5.6H4z");
    public static readonly Geometry Up = G("M11 20V7.8l-5.6 5.6L4 12l8-8 8 8-1.4 1.4L13 7.8V20z");
    public static readonly Geometry Extract = G("M11 3h2v10.2l3.6-3.6L18 11l-6 6-6-6 1.4-1.4 3.6 3.6z M4 19h16v2H4z");
    public static readonly Geometry Compare = G("F0 M3 4h7.5v16H3z M4.8 5.8v12.4h3.9V5.8z M13.5 4H21v16h-7.5z M15.3 5.8v12.4h3.9V5.8z M5.6 8h2.3v1.4H5.6z M5.6 11h2.3v1.4H5.6z M16.1 8h2.3v1.4h-2.3z M16.1 11h2.3v1.4h-2.3z M16.1 14h2.3v1.4h-2.3z");
    public static readonly Geometry Swap = G("M7 4 3 8l4 4V9h11V7H7z M17 12v3H6v2h11v3l4-4z");
    public static readonly Geometry Export = G("M5 20h14v-2H5z M11 4h2v8.2l3.6-3.6L18 10l-6 6-6-6 1.4-1.4 3.6 3.6z");
    public static readonly Geometry Globe = G("F0 M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20z M4.1 11h3.4c.1-2.4.6-4.6 1.4-6.2A8 8 0 0 0 4.1 11z M9.5 11h5c-.2-3.4-1.3-6.2-2.5-6.9-1.2.7-2.3 3.5-2.5 6.9z M16.5 11h3.4a8 8 0 0 0-4.8-6.2c.8 1.6 1.3 3.8 1.4 6.2z M4.1 13a8 8 0 0 0 4.8 6.2c-.8-1.6-1.3-3.8-1.4-6.2z M9.5 13c.2 3.4 1.3 6.2 2.5 6.9 1.2-.7 2.3-3.5 2.5-6.9z M16.5 13c-.1 2.4-.6 4.6-1.4 6.2a8 8 0 0 0 4.8-6.2z");
    public static readonly Geometry Mail = G("F0 M4 5h16a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2z M4.3 7 12 12.2 19.7 7z M4 8.6V17h16V8.6l-8 5.4z");
    public static readonly Geometry CodeBraces = G("M8.5 4H7a3 3 0 0 0-3 3v2.5c0 .8-.7 1.5-1.5 1.5v2c.8 0 1.5.7 1.5 1.5V17a3 3 0 0 0 3 3h1.5v-2H7a1 1 0 0 1-1-1v-2.5c0-1-.4-1.9-1.1-2.5.7-.6 1.1-1.5 1.1-2.5V7a1 1 0 0 1 1-1h1.5z M15.5 4H17a3 3 0 0 1 3 3v2.5c0 .8.7 1.5 1.5 1.5v2c-.8 0-1.5.7-1.5 1.5V17a3 3 0 0 1-3 3h-1.5v-2H17a1 1 0 0 0 1-1v-2.5c0-1 .4-1.9 1.1-2.5-.7-.6-1.1-1.5-1.1-2.5V7a1 1 0 0 0-1-1h-1.5z");
    public static readonly Geometry Copy = G("F0 M9 2h9a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H9a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2z M9 4v12h9V4z M4 7h1.5v13H15v1.5H5.5A1.5 1.5 0 0 1 4 20z");
    public static readonly Geometry Shield = G("F0 M12 2 20 5v6c0 5-3.4 9.4-8 11-4.6-1.6-8-6-8-11V5z M12 4.1 6 6.4V11c0 3.9 2.5 7.4 6 8.9 3.5-1.5 6-5 6-8.9V6.4z M11 13.6l4.6-4.6 1.4 1.4-6 6-3.5-3.5 1.4-1.4z");
    public static readonly Geometry Search = G("F0 M10.5 3a7.5 7.5 0 1 0 0 15a7.5 7.5 0 1 0 0-15z M10.5 5a5.5 5.5 0 1 0 0 11a5.5 5.5 0 1 0 0-11z M15.9 17.3l1.4-1.4 4.2 4.2-1.4 1.4z");
    public static readonly Geometry Info = G("F0 M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20z M12 3.8a8.2 8.2 0 1 0 0 16.4a8.2 8.2 0 1 0 0-16.4z M11.1 10h1.8v7h-1.8z M11.1 6.6h1.8v1.8h-1.8z");
    public static readonly Geometry More = G("M5 10.5a1.5 1.5 0 1 0 0 3a1.5 1.5 0 1 0 0-3z M12 10.5a1.5 1.5 0 1 0 0 3a1.5 1.5 0 1 0 0-3z M19 10.5a1.5 1.5 0 1 0 0 3a1.5 1.5 0 1 0 0-3z");
    public static readonly Geometry OpenExternal = G("M14 3h7v7h-2V6.4l-8.3 8.3-1.4-1.4L17.6 5H14z M5 5h6v2H5v12h12v-6h2v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2z");
}
