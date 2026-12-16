using System;
using AwAUI;
using AwAUI.Graphics;
using AwAUI.Render;

namespace Awam.App;

// Cache the moving stroke and gradient at native resolution. Markers, hover
// feedback and grids stay in the live display list.
internal sealed class ChartRaster(int byteBudget) : IDisposable
{
    static readonly SoftwareRenderBackend s_raster = new() { RasterThreads = 1 };
    BitmapRenderTarget? _target;
    VectorPath? _line;
    Color _color;
    Stroke? _stroke;
    float _topAlpha, _bottomAlpha;

    public bool TryDraw(DrawingContext dc, SeriesGeometry geometry, Rect plot, Color color, Stroke stroke,
        float shift, float scale, ChartScroll timeline, float topAlpha, float bottomAlpha)
    {
        if (!timeline.Enabled || !geometry.Timed || geometry.Line is not { } line || geometry.Area is not { } area ||
            !float.IsFinite(scale) || scale <= 0 || timeline.WindowMs <= 0)
        {
            ReleaseBuffer();
            return false;
        }

        // Include one sample on either side, plus room for the stroke and linear filtering.
        float pad = MathF.Ceiling((plot.Width * timeline.MaxElapsedMs / timeline.WindowMs + 2f) * scale) / scale;
        var size = new PixelSize((int)MathF.Ceiling((plot.Width + 2 * pad) * scale), (int)MathF.Ceiling(plot.Height * scale));
        if (size.Width < 1 || size.Height < 1 || (long)size.Width * size.Height > byteBudget / 4)
        {
            ReleaseBuffer();
            return false;
        }

        if (_target is null || _target.PixelSize != size || _target.Scale != scale)
        {
            ReleaseBuffer();
            _target = (BitmapRenderTarget)s_raster.CreateOffscreenTarget(size, scale);
        }
        if (!ReferenceEquals(_line, line) || _color != color || !Equals(_stroke, stroke) ||
            _topAlpha != topAlpha || _bottomAlpha != bottomAlpha)
        {
            using var recorder = new DrawingContext();
            recorder.Translate(pad - plot.Left, -plot.Top);
            recorder.FillPath(area, geometry.AreaPaint(plot, color, topAlpha, bottomAlpha));
            recorder.StrokePath(line, color, stroke);
            _target.Render(recorder.Finish(), new RenderOptions(default));
            _target.Bitmap.Invalidate(); // Same bitmap, new pixels: refresh the GPU texture.
            _line = line;
            _color = color;
            _stroke = stroke;
            _topAlpha = topAlpha;
            _bottomAlpha = bottomAlpha;
        }
        dc.Save();
        dc.ClipRect(plot, false);
        dc.DrawImage(_target.Bitmap, new Rect(plot.Left - pad - shift, plot.Top, size.Width / scale, size.Height / scale), ImageSampling.Linear);
        dc.Restore();
        return true;
    }

    public void Dispose() => ReleaseBuffer();

    internal void ReleaseBuffer()
    {
        _target?.Dispose();
        _target = null;
        _line = null;
    }
}
