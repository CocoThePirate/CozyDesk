using System.Runtime.InteropServices;

namespace CozyDesk.Mac;

[StructLayout(LayoutKind.Sequential)]
record struct Rect(double X, double Y, double W, double H);
[StructLayout(LayoutKind.Sequential)]
record struct Dot(double X, double Y);
[StructLayout(LayoutKind.Sequential)]
record struct Affine(double A, double B, double C, double D, double Tx, double Ty);

/// <summary>
/// The few pieces of macOS this needs, called directly. Messages to Objective-C objects all go through one function,
/// declared here once for each shape of arguments. Apple silicon only: Intel returns large structs differently.
/// </summary>
static unsafe partial class Mac
{
    const string ObjC = "/usr/lib/libobjc.A.dylib";
    const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] private static partial nint objc_getClass(string name);
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] private static partial nint sel_registerName(string name);
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] public static partial nint objc_allocateClassPair(nint parent, string name, nint extra);
    [LibraryImport(ObjC)] public static partial void objc_registerClassPair(nint type);
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] public static partial byte class_addMethod(nint type, nint selector, nint code, string types);
    [LibraryImport(ObjC)] public static partial nint objc_autoreleasePoolPush();
    [LibraryImport(ObjC)] public static partial void objc_autoreleasePoolPop(nint pool);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, nint a);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, nint a, nint b, nint c);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, nint a, nint b);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial void SendFloat(nint to, nint what, float a);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, double a);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, Dot a);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, Dot a, nint b);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, Rect a);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, Rect a, nint b);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, Rect a, nint style, nint backing, byte defer);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial nint Send(nint to, nint what, Affine a);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial Rect SendRect(nint to, nint what);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial double SendDouble(nint to, nint what);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] public static partial byte SendBool(nint to, nint what);

    [LibraryImport(CF)] public static partial nint CFRunLoopGetMain();
    [LibraryImport(CF)] public static partial double CFAbsoluteTimeGetCurrent();
    [LibraryImport(CF)] public static partial nint CFRunLoopTimerCreate(nint allocator, double first, double every, nuint flags, nint order, delegate* unmanaged<nint, nint, void> call, nint context);
    [LibraryImport(CF)] public static partial void CFRunLoopAddTimer(nint loop, nint timer, nint mode);
    [LibraryImport(CF)] public static partial nint CFPreferencesCopyAppValue(nint key, nint app);
    [LibraryImport(CF)] public static partial byte CFPreferencesAppSynchronize(nint app);
    [LibraryImport(CF)] public static partial void CFRelease(nint it);

    [LibraryImport(CG)] public static partial nint CGColorSpaceCreateDeviceRGB();
    [LibraryImport(CG)] public static partial nint CGBitmapContextCreate(void* data, nuint width, nuint height, nuint bits, nuint stride, nint space, uint info);
    [LibraryImport(CG)] public static partial nint CGBitmapContextCreateImage(nint context);
    [LibraryImport(CG)] public static partial void CGContextRelease(nint context);
    [LibraryImport(CG)] public static partial void CGImageRelease(nint image);
    [LibraryImport(CG)] public static partial uint CGMainDisplayID();
    [LibraryImport(CG)] public static partial uint CGDisplayIsAsleep(uint display);

    static readonly Dictionary<string, nint> Classes = [], Selectors = [];

    public static nint Class(string name) => Classes.TryGetValue(name, out var c) ? c : Classes[name] = objc_getClass(name);
    public static nint Sel(string name) => Selectors.TryGetValue(name, out var s) ? s : Selectors[name] = sel_registerName(name);
    public static nint New(string type) => Send(Send(Class(type), Sel("alloc")), Sel("init"));

    /// <summary>Lives until the current autorelease pool empties, unless something keeps it.</summary>
    public static nint Text(string s)
    {
        nint utf8 = Marshal.StringToCoTaskMemUTF8(s);
        try { return Send(Class("NSString"), Sel("stringWithUTF8String:"), utf8); }
        finally { Marshal.FreeCoTaskMem(utf8); }
    }

    public static string Read(nint text) => text == 0 ? "" : Marshal.PtrToStringUTF8(Send(text, Sel("UTF8String"))) ?? "";

    static readonly nint Rgb = OperatingSystem.IsMacOS() ? CGColorSpaceCreateDeviceRGB() : 0;

    /// <summary>A picture from premultiplied ARGB pixels, top row first. The caller releases it.</summary>
    public static nint Image(ReadOnlySpan<uint> pixels, int width, int height)
    {
        fixed (uint* p = pixels)
        {
            nint context = CGBitmapContextCreate(p, (nuint)width, (nuint)height, 8, (nuint)width * 4, Rgb, 2 /* alpha first, premultiplied */ | 2 << 12 /* little endian */);
            nint image = CGBitmapContextCreateImage(context);
            CGContextRelease(context);
            return image;
        }
    }
}
