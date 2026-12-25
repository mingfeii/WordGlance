using System;

namespace WordGlance;

internal readonly record struct PixelSelection(int X, int Y, int Width, int Height)
{
    public static PixelSelection? FromDrag(double x0, double y0, double x1, double y1,
        double viewWidth, double viewHeight, int imageWidth, int imageHeight)
    {
        if (viewWidth <= 0 || viewHeight <= 0 || imageWidth <= 0 || imageHeight <= 0 ||
            !double.IsFinite(x0) || !double.IsFinite(y0) || !double.IsFinite(x1) || !double.IsFinite(y1))
            return null;
        double sx = imageWidth / viewWidth, sy = imageHeight / viewHeight;
        int left = (int)Math.Floor(Math.Clamp(Math.Min(x0, x1) * sx, 0, imageWidth));
        int top = (int)Math.Floor(Math.Clamp(Math.Min(y0, y1) * sy, 0, imageHeight));
        int right = (int)Math.Ceiling(Math.Clamp(Math.Max(x0, x1) * sx, 0, imageWidth));
        int bottom = (int)Math.Ceiling(Math.Clamp(Math.Max(y0, y1) * sy, 0, imageHeight));
        // A click or tiny accidental movement is not a useful OCR region.
        if (right - left < 5 || bottom - top < 5) return null;
        return new(left, top, right - left, bottom - top);
    }
}
