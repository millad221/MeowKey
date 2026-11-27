using MeowKey.Core.Cat;
using Vortice.Direct2D1;

namespace MeowKey.Rendering;

/// <summary>Converts renderer-independent <see cref="PathData"/> into Direct2D geometry.</summary>
internal static class D2DPath
{
    public static ID2D1PathGeometry1 ToGeometry(ID2D1Factory1 factory, PathData path, bool filled = true)
    {
        var geo = factory.CreatePathGeometry();
        using var sink = geo.Open();
        sink.SetFillMode(FillMode.Winding);
        bool open = false;
        var begin = filled ? FigureBegin.Filled : FigureBegin.Hollow;
        foreach (var c in path.Commands)
        {
            switch (c.Op)
            {
                case PathOp.MoveTo:
                    if (open) sink.EndFigure(FigureEnd.Open);
                    sink.BeginFigure(c.P1, begin);
                    open = true;
                    break;
                case PathOp.LineTo:
                    sink.AddLine(c.P1);
                    break;
                case PathOp.CubicTo:
                    sink.AddBezier(new BezierSegment(c.P1, c.P2, c.P3));
                    break;
                case PathOp.Close:
                    if (open) sink.EndFigure(FigureEnd.Closed);
                    open = false;
                    break;
            }
        }
        if (open) sink.EndFigure(FigureEnd.Open);
        sink.Close();
        return geo;
    }
}
