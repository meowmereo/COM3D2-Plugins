@{
    Dll      = 'COM3D2.EditAccelerator.dll'
    Sources  = 'Index.cs', 'Lookups.cs', 'Plugin.cs', 'Tabs.cs'
    Refs     = 'mscorlib', 'System', 'System.Core', 'Assembly-CSharp', 'Assembly-CSharp-firstpass', 'UnityEngine', 'Newtonsoft.Json'
    # The hooks target compiler-generated names, so only this exact build is supported.
    Requires = @{
        'BepinEx\plugins\COM3D2.ShortMenuLoader.dll' = '2382fdbf794dc9052ee355ce7140a2cbdd3485f2f2694c96c69b26209ba5e4d7'
    }
}
