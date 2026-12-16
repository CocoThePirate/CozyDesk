using System.Collections.Concurrent;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using CozyDesk.Core;
using static CozyDesk.Mac.Mac;

namespace CozyDesk.Mac;

/// <summary>
/// The settings window: a page drawn by the Mac's own WebKit, which talks to the engine through one message handler.
/// It edits a copy of the config and sends it back whole, as the Windows control window does. Closing the window
/// releases the page and the memory it used.
/// </summary>
static class Settings
{
    static nint s_window, s_web, s_handler, s_delegate;
    static bool s_ready, s_menu;
    static readonly ConcurrentQueue<string> s_later = new();
    static string _lastStatus = "";

    public static string Describe() => s_window == 0 ? "closed" : s_ready ? "open, page loaded" : "open, page loading";

    public static void Open()
    {
        nint app = Send(Class("NSApplication"), Sel("sharedApplication"));
        if (!s_menu) { MakeMainMenu(app); s_menu = true; }
        if (s_window == 0) Create();
        Send(app, Sel("activateIgnoringOtherApps:"), 1);
        Send(s_window, Sel("makeKeyAndOrderFront:"), 0);
    }

    public static void Close()
    {
        if (s_window != 0) Send(s_window, Sel("close"));
    }

    static unsafe void Create()
    {
        if (s_handler == 0)
        {
            nint type = MakeClass("CozySettingsHandler", "NSObject",
                ("userContentController:didReceiveScriptMessage:", (nint)(delegate* unmanaged<nint, nint, nint, nint, void>)&OnMessage, "v@:@@"),
                ("windowWillClose:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnClosing, "v@:@"));
            class_addProtocol(type, objc_getProtocol("WKScriptMessageHandler"));
            s_handler = New(type);
            s_delegate = s_handler;
        }
        var frame = new Rect(0, 0, 480, 780);
        s_window = Send(Send(Class("NSWindow"), Sel("alloc")), Sel("initWithContentRect:styleMask:backing:defer:"), frame, 1 | 2 | 4 | 8, 2, 0);
        Send(s_window, Sel("setReleasedWhenClosed:"), 0);
        Send(s_window, Sel("setTitle:"), Text("CozyDesk"));
        Send(s_window, Sel("setContentMinSize:"), new Dot(400, 480));
        Send(s_window, Sel("setDelegate:"), s_delegate);
        Send(s_window, Sel("center"));

        nint config = Send(New("WKWebViewConfiguration"), Sel("autorelease"));
        Send(Send(config, Sel("userContentController")), Sel("addScriptMessageHandler:name:"), s_handler, Text("cozy"));
        s_web = Send(Send(Class("WKWebView"), Sel("alloc")), Sel("initWithFrame:configuration:"), frame, config);
        Send(s_web, Sel("setAutoresizingMask:"), 2 | 16);
        Send(s_window, Sel("setContentView:"), s_web);
        s_ready = false;
        _lastStatus = "";
        using var page = typeof(Settings).Assembly.GetManifestResourceStream("settings.html")!;
        using var reader = new StreamReader(page);
        Send(s_web, Sel("loadHTMLString:baseURL:"), Text(reader.ReadToEnd()), 0);
    }

    /// <summary>Accessory apps have no menu bar of their own, but the shortcuts for copy, paste and closing come from one.</summary>
    static void MakeMainMenu(nint app)
    {
        nint bar = New("NSMenu");
        foreach (var (title, items) in new (string, (string, string, string)[])[]
        {
            ("CozyDesk", [("Close Window", "performClose:", "w"), ("Quit CozyDesk", "terminate:", "q")]),
            ("Edit", [("Undo", "undo:", "z"), ("Redo", "redo:", "Z"), ("Cut", "cut:", "x"), ("Copy", "copy:", "c"), ("Paste", "paste:", "v"), ("Select All", "selectAll:", "a")]),
        })
        {
            nint menu = Send(Send(Class("NSMenu"), Sel("alloc")), Sel("initWithTitle:"), Text(title));
            foreach (var (name, action, key) in items) Send(menu, Sel("addItemWithTitle:action:keyEquivalent:"), Text(name), Sel(action), Text(key));
            nint holder = Send(bar, Sel("addItemWithTitle:action:keyEquivalent:"), Text(title), 0, Text(""));
            Send(holder, Sel("setSubmenu:"), menu);
        }
        Send(app, Sel("setMainMenu:"), bar);
    }

    [UnmanagedCallersOnly]
    static void OnClosing(nint self, nint what, nint note)
    {
        if (s_web != 0)
        {
            Send(Send(Send(s_web, Sel("configuration")), Sel("userContentController")), Sel("removeScriptMessageHandlerForName:"), Text("cozy"));
            Send(s_window, Sel("setContentView:"), 0);
            Drop(s_web);
        }
        Send(s_window, Sel("setDelegate:"), 0);
        nint window = s_window;
        (s_web, s_window, s_ready) = (0, 0, false);
        Send(window, Sel("autorelease"));
        App.Instance.SaveNow();
    }

    [UnmanagedCallersOnly]
    static void OnMessage(nint self, nint what, nint controller, nint message)
    {
        try { Receive(Read(Send(message, Sel("body")))); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException) { Console.Error.WriteLine(e.Message); }
    }

    static void Run(string script)
    {
        if (s_web != 0) Send(s_web, Sel("evaluateJavaScript:completionHandler:"), Text(script), 0);
    }

    /// <summary>Called by the engine about once a second, and more often for answers from the network.</summary>
    public static void Status()
    {
        Drain();
        if (!s_ready) return;
        string json = JsonSerializer.Serialize(App.Instance.Status(), CozyJson.Default.EngineStatus);
        if (json == _lastStatus) return;
        _lastStatus = json;
        Run($"cozy.status({json})");
    }

    public static void Drain()
    {
        while (s_later.TryDequeue(out var script)) Run(script);
    }

    static void Receive(string text)
    {
        using var doc = JsonDocument.Parse(text);
        var m = doc.RootElement;
        var app = App.Instance;
        switch (m.GetProperty("kind").GetString())
        {
            case "ready":
                s_ready = true;
                Run($"cozy.start({Start()})");
                _lastStatus = "";
                Status();
                break;
            case "apply":
                var next = CozyConfig.FromJson(m.GetProperty("config").GetRawText()).Sanitize();
                if (next.Link.Enabled && next.Link.Room.Length == 0) next.Link.Room = LinkSeal.NewRoom();
                next.Link.Name = LinkSeal.CleanName(next.Link.Name);
                app.Apply(next);
                break;
            case "do":
                switch (m.GetProperty("what").GetString())
                {
                    case "sweep": app.Sweep(); break;
                    case "visit": app.Summon(); break;
                    case "play": app.TogglePlay(); break;
                    case "gust": app.SendGust(); break;
                    case "sendVisit": app.SendVisit(); break;
                    case "lookOver": app.OpenLookout(app.Friend); break;
                    case "fight": app.StartFight(app.Friend); break;
                    case "recall": app.Recall(); break;
                    case "focus":
                        int minutes = m.GetProperty("minutes").GetInt32();
                        app.SetFocus(Math.Abs(minutes), together: minutes < 0); // below zero: ask friends to join in
                        break;
                    case "scrapbook": Run($"cozy.scrapbook({app.ScrapbookJson()})"); break;
                    case "openPacks": OpenPacks(); break;
                    case "reloadPacks":
                        app.LoadPacks();
                        Run($"cozy.start({Start()})");
                        break;
                    case "quit": app.Quit(); break;
                }
                break;
            case "copy":
                Copy(m.GetProperty("text").GetString() ?? "");
                break;
            case "copyCode":
                Copy(ShareCode.Write(app.Config));
                break;
            case "pasteCode":
                if (ShareCode.Read(Paste(), app.Config) is { } shared)
                {
                    shared.Enabled = true;
                    app.Apply(shared);
                    Run("cozy.pasted(true)");
                }
                else Run("cozy.pasted(false)");
                break;
            case "search":
                string town = m.GetProperty("text").GetString() ?? "";
                _ = Task.Run(async () =>
                {
                    var answer = await SkyWatch.Fetch(LocalWeather.SearchUrl(town));
                    var places = answer is null ? null : LocalWeather.ParsePlaces(answer);
                    s_later.Enqueue($"cozy.places({Json(w =>
                    {
                        if (places is null) { w.WriteNullValue(); return; }
                        w.WriteStartArray();
                        foreach (var p in places)
                        {
                            w.WriteStartObject();
                            w.WriteString("name", p.Name);
                            w.WriteNumber("latitude", p.Latitude);
                            w.WriteNumber("longitude", p.Longitude);
                            w.WriteEndObject();
                        }
                        w.WriteEndArray();
                    })})");
                });
                break;
            case "checkUpdate":
                _ = Task.Run(async () =>
                {
                    var answer = await SkyWatch.Fetch(UpdateCheck.Url);
                    var latest = answer is null ? null : UpdateCheck.Parse(answer, ".dmg");
                    s_later.Enqueue($"cozy.update({Json(w =>
                    {
                        if (latest is null) { w.WriteNullValue(); return; }
                        w.WriteStartObject();
                        w.WriteString("version", latest.Version.ToString());
                        w.WriteBoolean("newer", UpdateCheck.IsNewer(latest, Version));
                        w.WriteString("page", latest.Page);
                        w.WriteString("download", latest.Installer);
                        w.WriteEndObject();
                    })})");
                });
                break;
            case "open":
                string url = m.GetProperty("url").GetString() ?? "";
                // Only places this app has reason to send anyone.
                if (url.StartsWith("https://github.com/CocoThePirate/CozyDesk", StringComparison.Ordinal) || url == "https://open-meteo.com/")
                    Send(Send(Class("NSWorkspace"), Sel("sharedWorkspace")), Sel("openURL:"), Send(Class("NSURL"), Sel("URLWithString:"), Text(url)));
                break;
        }
    }

    public static Version Version => UpdateCheck.Trim(typeof(Settings).Assembly.GetName().Version ?? new(0, 0, 0));

    static void OpenPacks()
    {
        string folder = App.Instance.PacksFolder;
        try { PackExamples.Write(folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Send(Send(Class("NSWorkspace"), Sel("sharedWorkspace")), Sel("openURL:"), Send(Class("NSURL"), Sel("fileURLWithPath:"), Text(folder)));
    }

    static void Copy(string text)
    {
        nint board = Send(Class("NSPasteboard"), Sel("generalPasteboard"));
        Send(board, Sel("clearContents"));
        Send(board, Sel("setString:forType:"), Text(text), Text("public.utf8-plain-text"));
    }

    static string Paste() => Read(Send(Send(Class("NSPasteboard"), Sel("generalPasteboard")), Sel("stringForType:"), Text("public.utf8-plain-text")));

    // ---------------------------------------------------------------- what the page needs to know

    static string Json(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream)) write(w);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Pictures, presets, screens and packs: things that change rarely.</summary>
    static string Start() => Json(w =>
    {
        var app = App.Instance;
        w.WriteStartObject();
        w.WriteString("version", Version.ToString());
        w.WriteNumber("maxPets", Troupe.Max);
        w.WriteNumber("maxGroup", Visitors.MaxGroup);
        w.WriteNumber("detailedFrom", CompanionArt.DetailedFrom);
        w.WriteStartObject("portraits");
        var pixels = new uint[CompanionArt.Width * CompanionArt.Height];
        foreach (var kind in Enum.GetValues<CompanionKind>())
        {
            PetPainter.Compose(pixels, new uint[pixels.Length], CompanionArt.Width, CompanionArt.Height, false, new(kind, Pose.Sit, Weather.Fireflies, 5, -1000));
            w.WriteString(kind.ToString(), Png.DataUri(pixels, CompanionArt.Width, CompanionArt.Height));
        }
        var flyer = new uint[VisitorSprites.Width * VisitorSprites.Height];
        foreach (var (name, kind) in new[] { ("Butterfly", Animal.Butterfly), ("Bee", Animal.Bee), ("Bird", Animal.Songbird) })
        {
            VisitorSprites.Compose(flyer, kind, kind == Animal.Songbird ? 1 : 0, 0);
            w.WriteString(name, Png.DataUri(flyer, VisitorSprites.Width, VisitorSprites.Height));
        }
        w.WriteEndObject();
        w.WriteStartObject("gifts");
        var gift = new uint[PostcardArt.GiftSize * PostcardArt.GiftSize];
        foreach (var g in Enum.GetValues<Gift>().Where(g => g != Gift.None))
        {
            Array.Clear(gift);
            PostcardArt.DrawGift(gift, PostcardArt.GiftSize, PostcardArt.GiftSize, 0, 0, g);
            w.WriteString(g.ToString(), Png.DataUri(gift, PostcardArt.GiftSize, PostcardArt.GiftSize));
        }
        w.WriteEndObject();
        w.WriteNumber("maxNote", Postcard.MaxNote);
        w.WriteStartArray("presets");
        foreach (var p in Preset.BuiltIn) w.WriteRawValue(JsonSerializer.Serialize(p, CozyJson.Default.Preset));
        w.WriteEndArray();
        w.WriteStartArray("packs");
        foreach (var p in app.Packs)
        {
            w.WriteStartObject();
            w.WriteString("id", p.Type == PackType.Companion ? p.PetId : p.Id);
            w.WriteString("name", p.Name);
            w.WriteString("type", p.Type.ToString());
            w.WriteString("portrait", Png.DataUri(p.Frames[p.Animations["idle"].Frames[0]], p.Width, p.Height));
            w.WriteNumber("width", p.Width);
            w.WriteNumber("height", p.Height);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        var displays = Displays.List();
        w.WriteNumber("home", Displays.HomeIndex(displays, app.Config.Monitor));
        w.WriteStartArray("displays");
        foreach (var d in displays)
        {
            w.WriteStartObject();
            w.WriteString("id", d.Id);
            w.WriteString("name", d.Name);
            w.WriteBoolean("primary", d.Primary);
            w.WriteNumber("x", d.Frame.X);
            w.WriteNumber("y", -d.Frame.Top); // downwards, as the page draws
            w.WriteNumber("w", d.Frame.W);
            w.WriteNumber("h", d.Frame.H);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    });
}

/// <summary>Writes the smallest honest PNG: one IDAT, deflated, no filters. Enough for the settings window's portraits.</summary>
static class Png
{
    static readonly uint[] Crc = MakeTable();

    public static string DataUri(ReadOnlySpan<uint> premultiplied, int width, int height) =>
        "data:image/png;base64," + Convert.ToBase64String(Encode(premultiplied, width, height));

    public static byte[] Encode(ReadOnlySpan<uint> premultiplied, int width, int height)
    {
        var raw = new byte[(width * 4 + 1) * height];
        for (int y = 0, o = 0; y < height; y++)
        {
            raw[o++] = 0; // no filter
            for (int x = 0; x < width; x++)
            {
                uint p = premultiplied[y * width + x];
                uint a = p >> 24;
                byte Straight(int shift) => a == 0 ? (byte)0 : (byte)Math.Min(255, ((p >> shift) & 0xFF) * 255 / a);
                (raw[o], raw[o + 1], raw[o + 2], raw[o + 3]) = (Straight(16), Straight(8), Straight(0), (byte)a);
                o += 4;
            }
        }
        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Optimal)) z.Write(raw);
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Span<byte> header = stackalloc byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = 8; header[9] = 6; // 8 bits, RGBA
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", packed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    static void Chunk(Stream s, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> four = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(four, data.Length);
        s.Write(four);
        var name = Encoding.ASCII.GetBytes(type);
        s.Write(name);
        s.Write(data);
        uint crc = 0xFFFFFFFF;
        foreach (byte b in name) crc = Crc[(crc ^ b) & 0xFF] ^ (crc >> 8);
        foreach (byte b in data) crc = Crc[(crc ^ b) & 0xFF] ^ (crc >> 8);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(four, ~crc);
        s.Write(four);
    }

    static uint[] MakeTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            t[n] = c;
        }
        return t;
    }
}

/// <summary>The packs from the repository's examples folder, written next to the user's own for them to copy.</summary>
static class PackExamples
{
    /// <summary>Creates the folder, with examples whose names start with "_" so they are not loaded. Never overwrites anything.</summary>
    public static void Write(string folder)
    {
        Directory.CreateDirectory(folder);
        var assembly = typeof(PackExamples).Assembly;
        foreach (string name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith("examples/", StringComparison.Ordinal)) continue;
            string target = Path.Combine(folder, "_" + name["examples/".Length..]);
            if (File.Exists(target)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var from = assembly.GetManifestResourceStream(name)!;
            using var to = File.Create(target);
            from.CopyTo(to);
        }
        string help = Path.Combine(folder, "READ ME.txt");
        if (!File.Exists(help)) File.WriteAllText(help, """
            Your own companions, visitors and particles go here, one folder each.

            1. Copy one of the folders that start with "_" and remove the "_" from its name.
            2. Change sheet.png in any drawing program and pack.json in TextEdit.
            3. In CozyDesk, press Reload under Extras > Your own art.

            Every setting is explained at
            https://github.com/CocoThePirate/CozyDesk/blob/main/docs/CREATING_COMPANIONS.md

            """);
    }
}
