@{
    Dll      = 'COM3D2.EditAccelerator.dll'
    Sources  = '..\..\Shared\ModIndex.cs', 'Lookups.cs', 'Plugin.cs', 'Tabs.cs'
    Refs     = 'mscorlib', 'System', 'System.Core', 'Assembly-CSharp', 'Assembly-CSharp-firstpass', 'UnityEngine', 'Newtonsoft.Json'
    # The hooks target compiler-generated names, so only these exact builds are supported: COM3D2 and COM3D2.5.
    Requires = @{
        'BepinEx\plugins\COM3D2.ShortMenuLoader.dll' = '2382fdbf794dc9052ee355ce7140a2cbdd3485f2f2694c96c69b26209ba5e4d7', 'e0959568402d11fbada9b081fc6b0e3922045b84a530cd5cc9d3235e4c2367a9'
    }
}
