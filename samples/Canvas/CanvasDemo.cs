using OneUI.Canvas;
using OneUI.Components;

namespace CanvasSample;

/// <summary>Draws a small scene on a canvas: the same component runs natively and in the browser.</summary>
public partial class CanvasDemo
{
    public ElementRef Surface { get; } = new();

    protected override void OnMounted()
    {
        CanvasContext2D g = Surface.GetContext2D();
        g.FillStyle = "#f8fafc";
        g.FillRect(0, 0, 320, 200);

        // A gradient bar and a rounded rectangle.
        CanvasGradient bar = CanvasGradient.Linear(10, 0, 150, 0);
        bar.AddColorStop(0, "#2563eb");
        bar.AddColorStop(1, "#db2777");
        g.FillStyle = bar;
        g.FillRect(10, 10, 140, 24);
        g.FillStyle = "#16a34a";
        g.BeginPath();
        g.RoundRect(170, 10, 140, 24, 8);
        g.Fill();

        // Circles with a stroke, one dashed.
        g.FillStyle = "#f59e0b";
        g.BeginPath();
        g.Arc(40, 80, 24, 0, Math.PI * 2);
        g.Fill();
        g.StrokeStyle = "#111827";
        g.LineWidth = 3;
        g.Stroke();
        g.SetLineDash([6, 4]);
        g.BeginPath();
        g.Arc(110, 80, 24, 0, Math.PI * 2);
        g.Stroke();
        g.SetLineDash([]);

        // A polyline with round joins and caps, and a closed triangle with a miter join.
        g.LineWidth = 8;
        g.LineCap = CanvasLineCap.Round;
        g.LineJoin = CanvasLineJoin.Round;
        g.StrokeStyle = "#7c3aed";
        g.BeginPath();
        g.MoveTo(170, 100);
        g.LineTo(200, 60);
        g.LineTo(230, 100);
        g.LineTo(260, 60);
        g.Stroke();
        g.LineWidth = 6;
        g.LineJoin = CanvasLineJoin.Miter;
        g.LineCap = CanvasLineCap.Butt;
        g.StrokeStyle = "#dc2626";
        g.BeginPath();
        g.MoveTo(275, 100);
        g.LineTo(300, 60);
        g.LineTo(310, 100);
        g.ClosePath();
        g.Stroke();

        // Clipping and a shadow.
        g.Save();
        g.BeginPath();
        g.Arc(60, 150, 30, 0, Math.PI * 2);
        g.Clip();
        g.FillStyle = "#0ea5e9";
        g.FillRect(20, 120, 80, 30);
        g.FillStyle = "#e11d48";
        g.FillRect(20, 150, 80, 30);
        g.Restore();
        g.Save();
        g.ShadowColor = "rgba(0, 0, 0, 0.45)";
        g.ShadowBlur = 8;
        g.ShadowOffsetX = 4;
        g.ShadowOffsetY = 4;
        g.FillStyle = "#14b8a6";
        g.FillRect(130, 130, 50, 40);
        g.Restore();

        // Text, with a transform.
        g.FillStyle = "#0f172a";
        g.Font = "bold 18px sans-serif";
        g.FillText("Canvas 2D", 200, 150);
        g.Save();
        g.Translate(250, 190);
        g.Rotate(-0.3);
        g.Font = "12px sans-serif";
        g.FillText("rotated", 0, 0);
        g.Restore();
    }
}
