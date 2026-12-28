using System;
using System.Runtime.InteropServices;

namespace QuickLook.Plugin.Sai2;

[ComImport]
[Guid("e357fccd-a995-4576-b01f-234630154e96")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IThumbnailProvider
{
	void GetThumbnail(uint cx, out IntPtr phbmp, out WtsAlphaType pdwAlpha);
}
