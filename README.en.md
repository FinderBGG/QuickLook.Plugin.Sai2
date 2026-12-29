# Preview PaintTool SAI files in QuickLook

[简体中文](README.md) · English

Select a `.sai` or `.sai2` file in Windows File Explorer and press <kbd>Space</kbd>. Zoom in to check brushwork, copy the image, or save a PNG without opening PaintTool SAI.

**[Download the v1.2.0 plugin](https://github.com/FinderBGG/QuickLook.Plugin.Sai2/releases/download/v1.2.0/QuickLook.Plugin.Sai2-1.2.0.qlplugin)** · [All releases](https://github.com/FinderBGG/QuickLook.Plugin.Sai2/releases) · [Get QuickLook](https://github.com/QL-Win/QuickLook/releases/latest)

For **64-bit Windows (x64)**. Tested with QuickLook 4.5.0.

## Install or update

1. Start [QuickLook](https://github.com/QL-Win/QuickLook). Download the **`.qlplugin`** file above and leave it unopened.
2. Select the downloaded file in File Explorer, press <kbd>Space</kbd>, then click **Install**.
3. Restart QuickLook when prompted. Select a SAI drawing and press <kbd>Space</kbd> to preview it. Press <kbd>Space</kbd> again to close it.

Use the same steps to update. If you downloaded `Source code (zip)`, go back to [Releases](https://github.com/FinderBGG/QuickLook.Plugin.Sai2/releases/latest) and choose the file ending in `.qlplugin` under **Assets**.

## While viewing a drawing

| To… | Do this |
| --- | --- |
| Inspect brushwork | Scroll the mouse wheel to zoom. Large drawings open as an overview and sharpen where you pause. |
| Move around | Zoom in, then hold the left mouse button and drag. |
| Fit the drawing to the window | Double-click the canvas. |
| Copy or save the image | Use the copy or save button at the top right. Keep the preview open until the operation finishes. |
| Check the exported size | Open image details and compare the **Canvas**, **Preview** and **PNG** dimensions. |
| Check transparent edges | Switch between light and dark checkerboard backgrounds with the theme button. |
| Switch languages | Click **中** for Simplified Chinese or **EN** for English. The plugin remembers your choice. |

The plugin starts in Simplified Chinese on Chinese-language systems and English elsewhere. Switching languages leaves the rest of QuickLook unchanged.

## What resolution will I get?

**SAI2** files with a readable full-size composite can be saved as PNG at the original canvas size even when the preview is smaller. For very large drawings, saving a PNG uses less memory than copying the full image.

**Older SAI** files with clipping, masks, linework or special blending may use an embedded thumbnail or show an **Approximate preview** notice. When only a thumbnail is available, copying and saving use its resolution. Check the result in PaintTool SAI before delivering final artwork.

**File in use?** Wait for the drawing to finish saving, then click **Try again**. If the problem persists, [report it here](https://github.com/FinderBGG/QuickLook.Plugin.Sai2/issues/new) with the file type, canvas size, QuickLook version and error message. You can keep your artwork private.

## Thanks

Special thanks to [Wunkolo](https://github.com/Wunkolo) for creating and sharing [SaiThumbs](https://github.com/Wunkolo/SaiThumbs) and [libsai](https://github.com/Wunkolo/libsai). This plugin includes SaiThumbs to load SAI2 thumbnails quickly and show a thumbnail when the full composite is unavailable. You can press <kbd>Space</kbd> to preview drawings in QuickLook without installing anything else.

**Want to spot your drawings at a glance?** We recommend [downloading and installing SaiThumbs](https://wunkolo.itch.io/saithumbs) from Wunkolo’s itch.io page. This free Windows extension shows thumbnails for `.sai` and `.sai2` files directly in File Explorer. On Windows x64, choose `SaiThumbs-x64.zip` and follow the installation instructions on the download page.

Thank you to the [QuickLook](https://github.com/QL-Win/QuickLook) team for bringing quick file previews to Windows.

[Third-party notices](THIRD-PARTY-NOTICES.txt) · [Build and test](BUILD.md)
