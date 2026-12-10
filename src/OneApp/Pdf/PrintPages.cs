using OnePlatform.Printing;
using OneRender.Image;
using OneRender.Paged;
using OneRender.Painting;

namespace OneApp.Rendering;

/// <summary>
/// Draws the pages of a laid-out print document as bitmaps, for systems whose print interface takes pixels (Windows' GDI). A page is its page layer (the paper,
/// page background and margin boxes) with the page's part of the content drawn inside the margins, the same arrangement the PDF writer makes.
/// </summary>
internal sealed class PrintPages(PagedDocument document, IImageResolver images)
{
    /// <summary>The number of pages.</summary>
    public int Count => document.PageCount;

    /// <summary>Draws one page at the resolution the request asks for.</summary>
    public PrintPageBitmap Render(PrintPageRequest request)
    {
        var index = Math.Clamp(request.PageIndex, 0, document.PageCount - 1);
        var info = document.GetPage(index);
        var g = info.Geometry;
        // The sheet at the printer's resolution; the page is drawn as large as fits on it, centered, so a sheet of other proportions than the paper the page was
        // laid out for (the dialog's paper, then the printer's own) gets the page unstretched.
        var dpi = Math.Max(request.PreferredDpi, 72);
        var sheetWidth = Math.Max(1, (int)Math.Round(request.PageWidthPoints * dpi / 72));
        var sheetHeight = Math.Max(1, (int)Math.Round(request.PageHeightPoints * dpi / 72));
        var scale = Math.Max(request.PageWidthPoints > 0 && request.PageHeightPoints > 0 ? Math.Min(sheetWidth / g.Width, sheetHeight / g.Height) : dpi / 96.0, 0.1);
        var width = Math.Max(1, (int)Math.Round(g.Width * scale));
        var height = Math.Max(1, (int)Math.Round(g.Height * scale));
        var contentWidth = Math.Max(1, (int)Math.Round(g.ContentWidth * scale));
        var contentHeight = Math.Max(1, (int)Math.Round(g.ContentHeight * scale));

        // The paper first: white, with the page's own background and margin boxes over it.
        var paper = new RgbaImage(width, height, new byte[checked(width * height * 4)]);
        Array.Fill(paper.Pixels, (byte)255);
        var layer = document.GetPageLayer(index);
        if (layer is not null)
        {
            var drawn = DisplayListRasterizer.Render(layer, width, height, new RasterOptions { DevicePixelRatio = (float)scale, Background = PaintColor.White, Images = images });
            Array.Copy(drawn.Pixels, paper.Pixels, drawn.Pixels.Length);
        }

        // The content in the page area: painted so the page's region starts at the list's origin, and drawn on a surface of the area's size, which clips it.
        var list = new DisplayList();
        document.PaintContent(list, info.ContentRegion.X, info.ContentRegion.Y);
        var content = DisplayListRasterizer.Render(list, contentWidth, contentHeight, new RasterOptions { DevicePixelRatio = (float)scale, Background = new PaintColor(0f, 0f, 0f, 0f), Images = images });
        Compose(paper, content, (int)Math.Round(g.MarginLeft * scale), (int)Math.Round(g.MarginTop * scale));

        var sheet = paper;
        if (request.PageWidthPoints > 0 && request.PageHeightPoints > 0 && (sheetWidth != width || sheetHeight != height))
        {
            sheet = new RgbaImage(sheetWidth, sheetHeight, new byte[checked(sheetWidth * sheetHeight * 4)]);
            Array.Fill(sheet.Pixels, (byte)255);
            Compose(sheet, paper, (sheetWidth - width) / 2, (sheetHeight - height) / 2);
            (width, height) = (sheetWidth, sheetHeight);
        }

        // GDI wants blue, green, red, with an opaque sheet.
        var bgra = sheet.Pixels;
        for (var i = 0; i < bgra.Length; i += 4)
        {
            (bgra[i], bgra[i + 2], bgra[i + 3]) = (bgra[i + 2], bgra[i], 255);
        }

        return new PrintPageBitmap(width, height, bgra);
    }

    // Source-over of straight-alpha RGBA onto an opaque sheet.
    private static void Compose(RgbaImage sheet, RgbaImage top, int left, int upper)
    {
        for (var y = 0; y < top.Height; y++)
        {
            var sy = y + upper;
            if (sy < 0 || sy >= sheet.Height)
            {
                continue;
            }

            for (var x = 0; x < top.Width; x++)
            {
                var sx = x + left;
                if (sx < 0 || sx >= sheet.Width)
                {
                    continue;
                }

                var t = (y * top.Width + x) * 4;
                int a = top.Pixels[t + 3];
                if (a == 0)
                {
                    continue;
                }

                var s = (sy * sheet.Width + sx) * 4;
                for (var c = 0; c < 3; c++)
                {
                    sheet.Pixels[s + c] = (byte)((top.Pixels[t + c] * a + sheet.Pixels[s + c] * (255 - a) + 127) / 255);
                }
            }
        }
    }
}
