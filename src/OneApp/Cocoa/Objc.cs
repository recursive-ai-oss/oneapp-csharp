// The Objective-C runtime as the macOS desktop services need it: classes, selectors, typed objc_msgSend calls, NSString conversion, a class
// made at run time for callbacks, and the blocks AppKit and UserNotifications take as completion handlers. Everything here is the system's own
// API (libobjc and the frameworks Apple documents); nothing is bundled.
using System.Runtime.InteropServices;

namespace OneApp.Cocoa;

[StructLayout(LayoutKind.Sequential)]
internal struct CGSize
{
    public double Width, Height;
}

[StructLayout(LayoutKind.Sequential)]
internal struct CGRect
{
    public double X, Y, Width, Height;
}

internal static unsafe partial class Objc
{
    private const string Lib = "/usr/lib/libobjc.A.dylib";

    private static readonly nint MsgSend = NativeLibrary.GetExport(NativeLibrary.Load(Lib), "objc_msgSend");

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_allocateClassPair(nint superclass, string name, nuint extraBytes);

    [LibraryImport(Lib)]
    private static partial void objc_registerClassPair(nint cls);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool class_addMethod(nint cls, nint sel, nint imp, string types);

    [LibraryImport(Lib)]
    public static partial nint objc_retain(nint obj);

    [LibraryImport(Lib)]
    public static partial void objc_release(nint obj);

    [LibraryImport(Lib)]
    public static partial nint objc_autoreleasePoolPush();

    [LibraryImport(Lib)]
    public static partial void objc_autoreleasePoolPop(nint pool);

    [LibraryImport("libSystem.dylib")]
    public static partial int pthread_main_np();

    /// <summary>True on Apple silicon macOS, the only place these calls exist.</summary>
    public static bool IsSupported => OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    /// <summary>Loads the frameworks whose classes are looked up by name; a framework that is missing is skipped and its classes read as 0.</summary>
    public static void LoadFrameworks()
    {
        foreach (var f in new[] { "AppKit", "Foundation", "UserNotifications", "UniformTypeIdentifiers" })
        {
            NativeLibrary.TryLoad($"/System/Library/Frameworks/{f}.framework/{f}", out _);
        }
    }

    public static nint Class(string name) => objc_getClass(name);

    public static nint Sel(string name) => sel_registerName(name);

    public static nint Send(nint o, string sel) => Obj(o, Sel(sel));

    /// <summary>A new autoreleased NSString.</summary>
    public static nint NSString(string s)
    {
        var p = Marshal.StringToCoTaskMemUTF8(s);
        try
        {
            return Obj(Class("NSString"), Sel("stringWithUTF8String:"), p);
        }
        finally
        {
            Marshal.FreeCoTaskMem(p);
        }
    }

    public static string ToManaged(nint nsString)
    {
        if (nsString == 0)
        {
            return "";
        }

        var p = Obj(nsString, Sel("UTF8String"));
        return p == 0 ? "" : Marshal.PtrToStringUTF8(p) ?? "";
    }

    public static nint NSUrl(string path) => Obj(Class("NSURL"), Sel("fileURLWithPath:"), NSString(path));

    // ---- typed objc_msgSend. Argument types must match the Objective-C parameter types: BOOL is byte, NSInteger is nint, CGFloat is double.

    public static nint Obj(nint o, nint s) => ((delegate* unmanaged<nint, nint, nint>)MsgSend)(o, s);

    public static nint Obj<T1>(nint o, nint s, T1 a1) where T1 : unmanaged => ((delegate* unmanaged<nint, nint, T1, nint>)MsgSend)(o, s, a1);

    public static nint Obj<T1, T2>(nint o, nint s, T1 a1, T2 a2) where T1 : unmanaged where T2 : unmanaged => ((delegate* unmanaged<nint, nint, T1, T2, nint>)MsgSend)(o, s, a1, a2);

    public static nint Obj<T1, T2, T3>(nint o, nint s, T1 a1, T2 a2, T3 a3) where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged =>
        ((delegate* unmanaged<nint, nint, T1, T2, T3, nint>)MsgSend)(o, s, a1, a2, a3);

    public static nint Obj<T1, T2, T3, T4>(nint o, nint s, T1 a1, T2 a2, T3 a3, T4 a4) where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged =>
        ((delegate* unmanaged<nint, nint, T1, T2, T3, T4, nint>)MsgSend)(o, s, a1, a2, a3, a4);

    public static void Void(nint o, nint s) => ((delegate* unmanaged<nint, nint, void>)MsgSend)(o, s);

    public static void Void<T1>(nint o, nint s, T1 a1) where T1 : unmanaged => ((delegate* unmanaged<nint, nint, T1, void>)MsgSend)(o, s, a1);

    public static void Void<T1, T2>(nint o, nint s, T1 a1, T2 a2) where T1 : unmanaged where T2 : unmanaged => ((delegate* unmanaged<nint, nint, T1, T2, void>)MsgSend)(o, s, a1, a2);

    public static R Ret<R>(nint o, nint s) where R : unmanaged => ((delegate* unmanaged<nint, nint, R>)MsgSend)(o, s);

    public static nint Int(nint o, nint s) => ((delegate* unmanaged<nint, nint, nint>)MsgSend)(o, s);

    public static bool Bool(nint o, nint s) => ((delegate* unmanaged<nint, nint, byte>)MsgSend)(o, s) != 0;

    public static bool Bool<T1>(nint o, nint s, T1 a1) where T1 : unmanaged => ((delegate* unmanaged<nint, nint, T1, byte>)MsgSend)(o, s, a1) != 0;

    // ---- a class made at run time, for the callbacks AppKit and UserNotifications make into the app

    /// <summary>Makes a subclass of NSObject with the given methods, or returns it when it exists already.</summary>
    public static nint DefineClass(string name, ReadOnlySpan<(string Selector, nint Implementation, string Types)> methods)
    {
        var existing = Class(name);
        if (existing != 0)
        {
            return existing;
        }

        var cls = objc_allocateClassPair(Class("NSObject"), name, 0);
        if (cls == 0)
        {
            throw new InvalidOperationException($"Could not create the Objective-C class {name}.");
        }

        foreach (var (selector, imp, types) in methods)
        {
            if (!class_addMethod(cls, Sel(selector), imp, types))
            {
                throw new InvalidOperationException($"Could not add {selector} to {name}.");
            }
        }

        objc_registerClassPair(cls);
        return cls;
    }

    // ---- blocks. A completion handler is a pointer to a small structure whose function pointer AppKit calls with the block itself first.

    [StructLayout(LayoutKind.Sequential)]
    private struct BlockLiteral
    {
        public nint Isa;
        public int Flags;
        public int Reserved;
        public nint Invoke;
        public nint Descriptor;
        public nint Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlockDescriptor
    {
        public nuint Reserved;
        public nuint Size;
    }

    private const int BlockIsGlobal = 1 << 28;

    /// <summary>
    /// Makes a block with no captured variables that calls <paramref name="invoke"/> (an <c>[UnmanagedCallersOnly]</c> function whose first
    /// argument is the block). It is a "global" block, which the runtime never copies or frees, so the memory is kept for the process's life;
    /// <paramref name="context"/> is stored in it for the function to read with <see cref="BlockContext"/>.
    /// </summary>
    public static nint MakeBlock(nint invoke, nint context)
    {
        var block = (BlockLiteral*)NativeMemory.AllocZeroed((nuint)sizeof(BlockLiteral));
        var descriptor = (BlockDescriptor*)NativeMemory.AllocZeroed((nuint)sizeof(BlockDescriptor));
        descriptor->Size = (nuint)sizeof(BlockLiteral);
        block->Isa = NativeLibrary.GetExport(NativeLibrary.Load("/usr/lib/libSystem.dylib"), "_NSConcreteGlobalBlock");
        block->Flags = BlockIsGlobal;
        block->Invoke = invoke;
        block->Descriptor = (nint)descriptor;
        block->Context = context;
        return (nint)block;
    }

    public static nint BlockContext(nint block) => ((BlockLiteral*)block)->Context;

    /// <summary>Calls a block that takes one pointer-sized argument and returns nothing (the handlers UserNotifications passes).</summary>
    public static void CallBlock(nint block, nint arg)
    {
        if (block != 0)
        {
            ((delegate* unmanaged<nint, nint, void>)((BlockLiteral*)block)->Invoke)(block, arg);
        }
    }
}

/// <summary>An autorelease pool for the current scope.</summary>
internal readonly struct Pool : IDisposable
{
    private readonly nint _pool;

    public Pool() => _pool = Objc.objc_autoreleasePoolPush();

    public void Dispose() => Objc.objc_autoreleasePoolPop(_pool);
}
