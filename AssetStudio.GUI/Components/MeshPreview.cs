using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Vertex = OpenTK.Mathematics.Vector3;

namespace AssetStudio.GUI;

internal sealed class MeshPreview : Panel
{
    private readonly Vertex[] vertices;
    private readonly int[] triangles;
    private readonly PointF[] projected;
    private readonly Vertex center;
    private readonly float extent;
    private float yaw = -0.5f, pitch = 0.3f, zoom = 1;
    private Point last;

    public MeshPreview(Vertex[] vertices, int[] triangles)
    {
        this.vertices = vertices;
        this.triangles = triangles;
        projected = new PointF[vertices.Length];
        var min = vertices.Aggregate(Vertex.ComponentMin);
        var max = vertices.Aggregate(Vertex.ComponentMax);
        center = (min + max) * 0.5f;
        extent = Math.Max((max - min).Length, 0.0001f);
        Dock = DockStyle.Fill;
        DoubleBuffered = true;
        ResizeRedraw = true;
        MouseDown += (_, e) => { Focus(); last = e.Location; };
        MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            yaw += (e.X - last.X) * 0.01f;
            pitch += (e.Y - last.Y) * 0.01f;
            last = e.Location;
            Invalidate();
        };
        MouseWheel += (_, e) =>
        {
            zoom = Math.Clamp(zoom * MathF.Pow(1.1f, e.Delta / 120f), 0.05f, 20f);
            Invalidate();
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var scale = Math.Min(Width, Height) * zoom / extent;
        var (sy, cy) = MathF.SinCos(yaw);
        var (sp, cp) = MathF.SinCos(pitch);
        for (int i = 0; i < vertices.Length; i++)
        {
            var v = vertices[i] - center;
            var x = cy * v.X + sy * v.Z;
            var y = cp * v.Y - sp * (cy * v.Z - sy * v.X);
            projected[i] = new PointF(Width / 2f + x * scale, Height / 2f - y * scale);
        }
        using var pen = new Pen(ForeColor);
        for (int i = 0; i + 2 < triangles.Length; i += 3)
        {
            int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            if ((uint)a >= projected.Length || (uint)b >= projected.Length || (uint)c >= projected.Length) continue;
            e.Graphics.DrawLine(pen, projected[a], projected[b]);
            e.Graphics.DrawLine(pen, projected[b], projected[c]);
            e.Graphics.DrawLine(pen, projected[c], projected[a]);
        }
    }
}
