using System.Runtime.InteropServices;

namespace CozyDesk.Mac;

[StructLayout(LayoutKind.Sequential)]
record struct Rect(double X, double Y, double W, double H)
{
    public double Right => X + W;
    public double Top => Y + H;
    public bool Contains(Dot p) => p.X >= X && p.X < X + W && p.Y >= Y && p.Y < Y + H;
}
[StructLayout(LayoutKind.Sequential)]
record struct Dot(double X, double Y);
[StructLayout(LayoutKind.Sequential)]
record struct Affine(double A, double B, double C, double D, double Tx, double Ty);
[StructLayout(LayoutKind.Sequential)]
record struct Region(nuint X, nuint Y, nuint Z, nuint W, nuint H, nuint D);
[StructLayout(LayoutKind.Sequential)]
record struct Colour(double R, double G, double B, double A);

/// <summary>
/// The pieces of macOS this needs, called directly. Messages to Objective-C objects all go through one function,
/// declared here once for each shape of arguments. Apple silicon only: Intel returns large structs differently.
/// </summary>
static unsafe partial class Mac
{
    const string ObjC = "/usr/lib/libobjc.A.dylib";
    public const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    public const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    const string Metal = "/System/Library/Frameworks/Metal.framework/Metal";
    const string IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit";
    const string Audio = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";
    const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";

    /// <summary>Loads the frameworks whose classes are looked up by name: a class cannot be found before its framework is loaded.</summary>
    public static void LoadFrameworks()
    {
        foreach (var name in (string[])["AppKit", "QuartzCore", "Metal", "WebKit", "UserNotifications", "ServiceManagement"])
            NativeLibrary.TryLoad($"/System/Library/Frameworks/{name}.framework/{name}", out _);
    }

    // ---------------------------------------------------------------- Objective-C

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] private static partial nint objc_getClass(string name);
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] private static partial nint sel_registerName(string name);
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] public static partial nint objc_allocateClassPair(nint parent, string name, nint extra);
    [LibraryImport(ObjC)] public static partial void objc_registerClassPair(nint type);
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] public static partial byte class_addMethod(nint type, nint selector, nint code, string types);
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] public static partial nint objc_getProtocol(string name);
    [LibraryImport(ObjC)] public static partial byte class_addProtocol(nint type, nint protocol);
    [LibraryImport(ObjC)] public static partial nint objc_autoreleasePoolPush();
    [LibraryImport(ObjC)] public static partial void objc_autoreleasePoolPop(nint pool);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, nint a);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, nint a, nint b);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, nint a, nint b, nint c);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, nint a, nint b, nint c, nint d);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, nint a, nint b, nint c, nint d, nint e);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial void SendFloat(nint to, nint what, float a);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, double a);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, double a, nint b);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, double a, double b);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, Dot a);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, Dot a, nint b);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, nint a, Dot b, nint c);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, Rect a);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, Rect a, nint b);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, Rect a, nint b, nint c);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, Rect a, nint style, nint backing, byte defer);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, Affine a);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, Colour a);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, Region a, nint level, void* bytes, nint stride);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, void* bytes, nint length, nint index);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial Rect SendRect(nint to, nint what);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial Dot SendDot(nint to, nint what);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial Dot SendDot(nint to, nint what, Dot a, nint b);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial double SendDouble(nint to, nint what);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial byte SendBool(nint to, nint what);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial void* SendPointer(nint to, nint what);

    static readonly Dictionary<string, nint> Classes = [], Selectors = [];

    public static nint Class(string name) => Classes.TryGetValue(name, out var c) ? c : Classes[name] = objc_getClass(name);
    public static nint Sel(string name) => Selectors.TryGetValue(name, out var s) ? s : Selectors[name] = sel_registerName(name);
    public static nint New(string type) => New(Class(type));
    public static nint New(nint type) => Send(Send(type, Sel("alloc")), Sel("init"));
    /// <summary>Keeps an object beyond the current autorelease pool.</summary>
    public static nint Keep(nint o) { if (o != 0) Send(o, Sel("retain")); return o; }
    public static void Drop(nint o) { if (o != 0) Send(o, Sel("release")); }

    /// <summary>Lives until the current autorelease pool empties, unless something keeps it.</summary>
    public static nint Text(string s)
    {
        nint utf8 = Marshal.StringToCoTaskMemUTF8(s);
        try { return Send(Class("NSString"), Sel("stringWithUTF8String:"), utf8); }
        finally { Marshal.FreeCoTaskMem(utf8); }
    }

    public static string Read(nint text) => text == 0 ? "" : Marshal.PtrToStringUTF8(Send(text, Sel("UTF8String"))) ?? "";
    public static nint Number(double v) => Send(Class("NSNumber"), Sel("numberWithDouble:"), v);
    public static nint Count(nint array) => array == 0 ? 0 : Send(array, Sel("count"));
    public static nint At(nint array, nint i) => Send(array, Sel("objectAtIndex:"), i);
    public static nint Get(nint dictionary, string key) => dictionary == 0 ? 0 : Send(dictionary, Sel("objectForKey:"), Text(key));
    public static double Double(nint number, double otherwise = 0) => number == 0 ? otherwise : SendDouble(number, Sel("doubleValue"));

    /// <summary>A class made here, whose methods are C# functions.</summary>
    public static nint MakeClass(string name, string parent, params ReadOnlySpan<(string Selector, nint Code, string Types)> methods)
    {
        nint type = objc_allocateClassPair(Class(parent), name, 0);
        foreach (var (selector, code, types) in methods) class_addMethod(type, Sel(selector), code, types);
        objc_registerClassPair(type);
        Classes[name] = type;
        return type;
    }

    /// <summary>A block that does nothing, for methods that insist on being given one. It lives for good.</summary>
    public static nint EmptyBlock => s_empty != 0 ? s_empty : s_empty = MakeEmptyBlock();
    static nint s_empty;

    static nint MakeEmptyBlock()
    {
        nint system = NativeLibrary.Load("/usr/lib/libSystem.B.dylib");
        var descriptor = (ulong*)NativeMemory.AllocZeroed(16);
        descriptor[1] = 32;
        var block = (nint*)NativeMemory.AllocZeroed(32);
        block[0] = NativeLibrary.GetExport(system, "_NSConcreteGlobalBlock");
        ((int*)block)[2] = 1 << 28; // global
        block[2] = (nint)(delegate* unmanaged<nint, nint, nint, void>)&Nothing;
        block[3] = (nint)descriptor;
        return (nint)block;
    }

    [UnmanagedCallersOnly] static void Nothing(nint block, nint a, nint b) { }

    // ---------------------------------------------------------------- Core Foundation

    [LibraryImport(CF)] public static partial nint CFRunLoopGetMain();
    [LibraryImport(CF)] public static partial double CFAbsoluteTimeGetCurrent();
    [LibraryImport(CF)] public static partial nint CFRunLoopTimerCreate(nint allocator, double first, double every, nuint flags, nint order, delegate* unmanaged<nint, nint, void> call, nint context);
    [LibraryImport(CF)] public static partial void CFRunLoopAddTimer(nint loop, nint timer, nint mode);
    [LibraryImport(CF)] public static partial void CFRunLoopTimerSetNextFireDate(nint timer, double when);
    [LibraryImport(CF)] public static partial nint CFPreferencesCopyAppValue(nint key, nint app);
    [LibraryImport(CF)] public static partial byte CFPreferencesAppSynchronize(nint app);
    [LibraryImport(CF)] public static partial void CFRelease(nint it);

    /// <summary>A constant exported by a framework, such as a key or a mode.</summary>
    public static nint Constant(string library, string name) => *(nint*)NativeLibrary.GetExport(NativeLibrary.Load(library), name);

    // ---------------------------------------------------------------- Core Graphics

    [LibraryImport(CG)] public static partial nint CGColorSpaceCreateDeviceRGB();
    [LibraryImport(CG)] public static partial nint CGBitmapContextCreate(void* data, nuint width, nuint height, nuint bits, nuint stride, nint space, uint info);
    [LibraryImport(CG)] public static partial nint CGBitmapContextCreateImage(nint context);
    [LibraryImport(CG)] public static partial void CGContextRelease(nint context);
    [LibraryImport(CG)] public static partial void CGImageRelease(nint image);
    [LibraryImport(CG)] public static partial uint CGMainDisplayID();
    [LibraryImport(CG)] public static partial uint CGDisplayIsAsleep(uint display);
    [LibraryImport(CG)] public static partial uint CGDisplayVendorNumber(uint display);
    [LibraryImport(CG)] public static partial uint CGDisplayModelNumber(uint display);
    [LibraryImport(CG)] public static partial uint CGDisplaySerialNumber(uint display);
    [LibraryImport(CG)] public static partial uint CGDisplayUnitNumber(uint display);
    [LibraryImport(CG)] public static partial nint CGWindowListCopyWindowInfo(uint options, uint relativeTo);
    [LibraryImport(CG)] public static partial byte CGRectMakeWithDictionaryRepresentation(nint dictionary, Rect* rect);
    [LibraryImport(CG)] public static partial nint CGSessionCopyCurrentDictionary();
    [LibraryImport(CG)] public static partial double CGEventSourceSecondsSinceLastEventType(int state, uint type);

    [LibraryImport(CG)] public static partial void CGContextSaveGState(nint c);
    [LibraryImport(CG)] public static partial void CGContextRestoreGState(nint c);
    [LibraryImport(CG)] public static partial void CGContextTranslateCTM(nint c, double x, double y);
    [LibraryImport(CG)] public static partial void CGContextScaleCTM(nint c, double x, double y);
    [LibraryImport(CG)] public static partial void CGContextSetRGBFillColor(nint c, double r, double g, double b, double a);
    [LibraryImport(CG)] public static partial void CGContextSetRGBStrokeColor(nint c, double r, double g, double b, double a);
    [LibraryImport(CG)] public static partial void CGContextSetLineWidth(nint c, double width);
    [LibraryImport(CG)] public static partial void CGContextSetLineCap(nint c, int cap);
    [LibraryImport(CG)] public static partial void CGContextBeginPath(nint c);
    [LibraryImport(CG)] public static partial void CGContextMoveToPoint(nint c, double x, double y);
    [LibraryImport(CG)] public static partial void CGContextAddLineToPoint(nint c, double x, double y);
    [LibraryImport(CG)] public static partial void CGContextAddCurveToPoint(nint c, double x1, double y1, double x2, double y2, double x, double y);
    [LibraryImport(CG)] public static partial void CGContextClosePath(nint c);
    [LibraryImport(CG)] public static partial void CGContextStrokePath(nint c);
    [LibraryImport(CG)] public static partial void CGContextEOClip(nint c);
    [LibraryImport(CG)] public static partial void CGContextClipToRect(nint c, Rect r);
    [LibraryImport(CG)] public static partial void CGContextFillRect(nint c, Rect r);
    [LibraryImport(CG)] public static partial void CGContextFillEllipseInRect(nint c, Rect r);
    [LibraryImport(CG)] public static partial void CGContextStrokeEllipseInRect(nint c, Rect r);
    [LibraryImport(CG)] public static partial nint CGGradientCreateWithColorComponents(nint space, double* components, double* locations, nuint count);
    [LibraryImport(CG)] public static partial void CGGradientRelease(nint gradient);
    [LibraryImport(CG)] public static partial void CGContextDrawLinearGradient(nint c, nint gradient, Dot start, Dot end, uint options);
    [LibraryImport(CG)] public static partial void CGContextDrawRadialGradient(nint c, nint gradient, Dot startCentre, double startRadius, Dot endCentre, double endRadius, uint options);

    public static readonly nint Rgb = OperatingSystem.IsMacOS() ? CGColorSpaceCreateDeviceRGB() : 0;
    /// <summary>Premultiplied alpha first, little endian: the bytes go blue, green, red, alpha, as Metal's BGRA8 wants.</summary>
    public const uint Bgra = 2 | 2 << 12;

    /// <summary>A picture from premultiplied ARGB pixels, top row first. The caller releases it.</summary>
    public static nint Image(ReadOnlySpan<uint> pixels, int width, int height)
    {
        fixed (uint* p = pixels)
        {
            nint context = CGBitmapContextCreate(p, (nuint)width, (nuint)height, 8, (nuint)width * 4, Rgb, Bgra);
            nint image = CGBitmapContextCreateImage(context);
            CGContextRelease(context);
            return image;
        }
    }

    // ---------------------------------------------------------------- Metal, power, sound and keys

    [LibraryImport(Metal)] public static partial nint MTLCreateSystemDefaultDevice();

    [LibraryImport(IOKit)] public static partial nint IOPSCopyPowerSourcesInfo();
    [LibraryImport(IOKit)] public static partial nint IOPSCopyPowerSourcesList(nint blob);
    [LibraryImport(IOKit)] public static partial nint IOPSGetPowerSourceDescription(nint blob, nint source);
    [LibraryImport(IOKit)] public static partial nint IOPSGetProvidingPowerSourceType(nint blob);

    [StructLayout(LayoutKind.Sequential)]
    public struct StreamFormat { public double Rate; public uint Format, Flags, BytesPerPacket, FramesPerPacket, BytesPerFrame, Channels, Bits, Reserved; }
    [LibraryImport(Audio)] public static partial int AudioQueueNewOutput(StreamFormat* format, delegate* unmanaged<nint, nint, nint, void> callback, nint user, nint loop, nint mode, uint flags, nint* queue);
    [LibraryImport(Audio)] public static partial int AudioQueueAllocateBuffer(nint queue, uint bytes, nint* buffer);
    [LibraryImport(Audio)] public static partial int AudioQueueEnqueueBuffer(nint queue, nint buffer, uint descriptions, nint none);
    [LibraryImport(Audio)] public static partial int AudioQueueStart(nint queue, nint when);
    [LibraryImport(Audio)] public static partial int AudioQueueStop(nint queue, byte immediately);
    [LibraryImport(Audio)] public static partial int AudioQueueDispose(nint queue, byte immediately);

    [StructLayout(LayoutKind.Sequential)] public struct HotKeyId { public uint Signature, Id; }
    [StructLayout(LayoutKind.Sequential)] public struct EventType { public uint Class, Kind; }
    [LibraryImport(Carbon)] public static partial nint GetApplicationEventTarget();
    [LibraryImport(Carbon)] public static partial int RegisterEventHotKey(uint key, uint modifiers, HotKeyId id, nint target, uint options, nint* hotkey);
    [LibraryImport(Carbon)] public static partial int UnregisterEventHotKey(nint hotkey);
    [LibraryImport(Carbon)] public static partial int InstallEventHandler(nint target, delegate* unmanaged<nint, nint, nint, int> handler, nuint count, EventType* types, nint user, nint* handlerRef);
}
