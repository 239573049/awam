using System;
using System.Runtime.InteropServices;

namespace Awam.App;

// AppKit activation policy is process-wide. Called on the desktop UI thread only.
internal static class MacDock
{
    const string ObjC = "/usr/lib/libobjc.A.dylib";
    const int Regular = 0, Accessory = 1;
    static bool _menuBarOnly;

    public static void SetMenuBarOnly(bool enabled)
    {
        if (!OperatingSystem.IsMacOS() || enabled == _menuBarOnly) return;
        var cls = objc_getClass("NSApplication");
        if (cls == 0) return;
        var app = Send(cls, sel_registerName("sharedApplication"));
        if (app != 0 && SetPolicy(app, sel_registerName("setActivationPolicy:"), enabled ? Accessory : Regular) != 0)
            _menuBarOnly = enabled;
    }

    [DllImport(ObjC)] static extern nint objc_getClass(string name);
    [DllImport(ObjC)] static extern nint sel_registerName(string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern nint Send(nint receiver, nint selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern byte SetPolicy(nint receiver, nint selector, nint policy);
}
