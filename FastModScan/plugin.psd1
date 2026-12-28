@{
    Dll     = 'COM3D2.FastModScan.dll'
    # The scanner is shared with EditAccelerator.
    Sources = 'Plugin.cs', '..\EditAccelerator\Index.cs'
    Refs    = 'mscorlib', 'System', 'System.Core', 'UnityEngine'
}
