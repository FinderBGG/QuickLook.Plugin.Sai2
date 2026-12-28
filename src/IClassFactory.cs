using System;
using System.Runtime.InteropServices;

namespace QuickLook.Plugin.Sai2;

[ComImport]
[Guid("00000001-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IClassFactory
{
	void CreateInstance([MarshalAs(UnmanagedType.IUnknown)] object pUnkOuter, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppvObject);

	void LockServer([MarshalAs(UnmanagedType.Bool)] bool fLock);
}
