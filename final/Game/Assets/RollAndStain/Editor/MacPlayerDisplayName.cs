#if UNITY_STANDALONE_OSX
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;
using UnityEditor.OSXStandalone;

static class MacPlayerDisplayName
{
    [PostProcessBuild]
    static void SetDisplayName(BuildTarget target, string output)
    {
        if (target != BuildTarget.StandaloneOSX || !output.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
            return;

        // Unity copies the filename-safe executable name into the macOS display name.
        var path = Path.Combine(output, "Contents", "Info.plist");
        var plist = new PlistDocument();
        plist.ReadFromFile(path);
        plist.root.SetString("CFBundleName", PlayerSettings.productName);
        plist.root.SetString("CFBundleDisplayName", PlayerSettings.productName);
        plist.WriteToFile(path);
        MacOSCodeSigning.CodeSignAppBundle(output);
    }
}
#endif
