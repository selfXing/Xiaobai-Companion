using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Three small alpha surfaces follow the actor, the unfolded wings and the
// orbit/landing marker. They are never input targets or activation owners.
internal sealed class MagicLayer : PassiveSurface
{
  [StructLayout(LayoutKind.Sequential, Pack = 1)]
  struct Blend
  {
    public byte op, flags, alpha, format;
  }

  [StructLayout(LayoutKind.Sequential)]
  struct Info
  {
    public uint bytes;
    public int width, height;
    public ushort planes, bits;
    public uint compression, size;
    public int xppm, yppm;
    public uint used, important;
  }

  [DllImport("user32.dll")]
  static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dc, ref Point dest, ref Size sz, IntPtr src, ref Point o, uint key, ref Blend b, int flags);
  [DllImport("user32.dll")]
  static extern bool SetWindowPos(IntPtr win, IntPtr after, int x, int y, int w, int h, uint flags);
  [DllImport("gdi32.dll")]
  static extern IntPtr CreateCompatibleDC(IntPtr dc);
  [DllImport("gdi32.dll")]
  static extern IntPtr CreateDIBSection(IntPtr dc, ref Info header, uint usage, out IntPtr bits, IntPtr section, uint offset);
  [DllImport("gdi32.dll")]
  static extern bool DeleteDC(IntPtr dc);
  [DllImport("gdi32.dll")]
  static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
  [DllImport("gdi32.dll")]
  static extern bool DeleteObject(IntPtr o);
  protected override CreateParams CreateParams
  {
    get
    {
      var c = base.CreateParams;
      c.ExStyle |= 0x80020;
      return c;
    }
  }

  readonly int plane;
  Bitmap buffer;
  Graphics canvas;
  IntPtr bitmap, old, dc;
  internal MagicLayer(int index)
  {
    plane = index;
    AutoScaleMode = AutoScaleMode.None;
    FormBorderStyle = FormBorderStyle.None;
    StartPosition = FormStartPosition.Manual;
    Text = "小白 · " + (plane == 0 ? "星翼" : plane == 1 ? "魔法" : "星轨");
  }

  bool Prepare(Size size)
  {
    if (buffer != null && buffer.Size == size)
      return true;
    ReleaseSurface();
    if (size.Width <= 0 || size.Height <= 0 || size.Width > 3200 || size.Height > 2200)
      return false;
    IntPtr bits;
    var header = new Info
    {
      bytes = 40,
      width = size.Width,
      height = -size.Height,
      planes = 1,
      bits = 32
    };
    dc = CreateCompatibleDC(IntPtr.Zero);
    bitmap = CreateDIBSection(dc, ref header, 0, out bits, IntPtr.Zero, 0);
    if (dc == IntPtr.Zero || bitmap == IntPtr.Zero || bits == IntPtr.Zero)
    {
      ReleaseSurface();
      return false;
    }

    old = SelectObject(dc, bitmap);
    buffer = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, bits);
    canvas = Graphics.FromImage(buffer);
    canvas.SmoothingMode = SmoothingMode.AntiAlias;
    canvas.PixelOffsetMode = PixelOffsetMode.HighQuality;
    return true;
  }

  void ReleaseSurface()
  {
    if (canvas != null)
    {
      canvas.Dispose();
      canvas = null;
    }

    if (buffer != null)
    {
      buffer.Dispose();
      buffer = null;
    }

    if (old != IntPtr.Zero)
      SelectObject(dc, old);
    if (bitmap != IntPtr.Zero)
      DeleteObject(bitmap);
    if (dc != IntPtr.Zero)
      DeleteDC(dc);
    bitmap = dc = old = IntPtr.Zero;
  }

  internal void SoftHide()
  {
    if (Visible)
      Hide();
    if (buffer != null)
      ReleaseSurface();
  }

  internal void Present(Dragon d, IntPtr actor)
  {
    var r = d.box;
    float sx = r.Width / 192f, sy = r.Height / 208f;
    float x = r.Left, y = r.Top, dx = -38, dy = -46, w = 268, h = 294;
    if (plane == 0)
    {
      dx = -116;
      w = 424;
    }

    if (plane == 1 && (d.spell == Spell.Spark || d.spell == Spell.Breath || d.spell == Spell.Sneeze || d.spell == Spell.Frost))
    {
      w = d.reach + 298;
      dx = d.left ? 192 + 38 - w : -38;
      dy = -86;
      h = 364;
    }

    if (plane == 1)
    {
      if (d.Festive(d.now))
      {
        dx = -113;
        dy = -80;
        w = 423;
        h = 340;
      }

      if (d.spell == Spell.Shower)
      {
        dx = -363;
        dy = -184;
        w = 918;
        h = 563;
      }
      else if (d.spell == Spell.Twins || d.spell == Spell.Nova)
      {
        dx = -103;
        w = 398;
        dy = -82;
        h = 362;
      }
      else if (d.spell == Spell.Ink)
      {
        dx = -174;
        dy = -166;
        w = 540;
        h = 540;
      }
    }

    if (plane == 2)
    {
      if (d.spell == Spell.Ink)
      {
        x = d.orbit.X;
        y = d.orbit.Y;
        dx = -349;
        dy = -245;
        w = 698;
        h = 490;
      }
      else if (d.spell == Spell.Comets)
      {
        x = d.orbit.X;
        y = d.orbit.Y;
        dx = dy = -112;
        w = h = 224;
      }
      else
      {
        x = d.destination.X;
        y = d.destination.Y;
      }
    }

    Point dest = new Point((int)Math.Floor(x + sx * dx), (int)Math.Floor(y + sy * dy));
    var size = new Size((int)Math.Ceiling(w * sx) + 1, (int)Math.Ceiling(h * sy) + 1);
    if (!Prepare(size))
    {
      SoftHide();
      return;
    }

    canvas.ResetTransform();
    canvas.ResetClip();
    canvas.Clear(Color.Transparent);
    canvas.TranslateTransform(x - dest.X, y - dest.Y);
    canvas.ScaleTransform(sx, sy);
    var state = canvas.Save();
    try
    {
      if (plane == 0)
        Arcana.Behind(canvas, d);
      else if (plane == 1)
        Arcana.Front(canvas, d);
      else
        Arcana.Remote(canvas, d);
    }
    finally
    {
      canvas.Restore(state);
    }

    canvas.Flush(FlushIntention.Sync);
    var blend = new Blend
    {
      alpha = 255,
      format = 1
    };
    var origin = Point.Empty;
    if (!Visible)
    {
      Bounds = new Rectangle(dest, size);
      Show();
      SetWindowPos(Handle, plane == 0 ? actor : (IntPtr)(-1), 0, 0, 0, 0, 0x13);
    }

    if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref dest, ref size, dc, ref origin, 0, ref blend, 2))
      SoftHide();
  }

  protected override void Dispose(bool disposing)
  {
    if (disposing)
      ReleaseSurface();
    base.Dispose(disposing);
  }
}

internal sealed class MagicLayers : IDisposable
{
  internal readonly MagicLayer behind = new MagicLayer(0), front = new MagicLayer(1), remote = new MagicLayer(2);
  internal void ShowMagic(Dragon d, IntPtr actor)
  {
    try
    {
      if (d.RearLayer)
        behind.Present(d, actor);
      else
        behind.SoftHide();
      front.Present(d, actor);
      if (d.FarLayer)
        remote.Present(d, actor);
      else
        remote.SoftHide();
    }
    catch (ExternalException)
    {
      HideAll();
    }
    catch (ArgumentException)
    {
      HideAll();
    }
  }

  internal void HideAll()
  {
    behind.SoftHide();
    front.SoftHide();
    remote.SoftHide();
  }

  public void Dispose()
  {
    behind.Dispose();
    front.Dispose();
    remote.Dispose();
  }
}

// Coordinate space is the 192x208 approved sprite cell. Every motion uses
// elapsed time. Timing is independent of monitor DPI and the frame limiter.
internal static partial class Arcana
{
  internal static readonly Color Lilac = Color.FromArgb(201, 149, 255), Ink = Color.FromArgb(92, 48, 195), Amethyst = Color.FromArgb(139, 68, 255), Purple = Color.FromArgb(151, 51, 250), Orchid = Color.FromArgb(222, 108, 255), Aqua = Color.FromArgb(82, 223, 248), Pink = Color.FromArgb(255, 113, 178), Gold = Color.FromArgb(255, 192, 77), White = Color.White, Frost = Color.FromArgb(230, 244, 255);
  const float Tau = 6.28318531f;
  static float C(float f)
  {
    return Dragon.Cap(f);
  }

  static float E(float f)
  {
    return Dragon.Ease(f);
  }

  static float Cos(float f)
  {
    return (float)Math.Cos(f);
  }

  static float Sin(float f)
  {
    return (float)Math.Sin(f);
  }

  static float Frac(float f)
  {
    return f - (float)Math.Floor(f);
  }

  static float Seed(int i)
  {
    return Frac(1476.93f * Sin(i * 1.17231f + 7.8901f));
  }

  static PointF P(float x, float y)
  {
    return new PointF(x, y);
  }

  static Color A(Color c, float f)
  {
    return Color.FromArgb((int)(C(f) * 255 + .5f), c);
  }

  static void Disk(Graphics g, float x, float y, float r, Color color, float a)
  {
    if (a <= .001f || r <= .01f)
      return;
    using (var brush = new SolidBrush(A(color, a)))
      g.FillEllipse(brush, x - r, y - r, 2 * r, 2 * r);
  }

  static void Halo(Graphics g, float x, float y, float r, Color color, float a)
  {
    if (a <= .002f || r < .51f)
      return;
    using (var path = new GraphicsPath())
    {
      path.AddEllipse(x - r, y - r, 2 * r, 2 * r);
      using (var b = new PathGradientBrush(path))
      {
        b.CenterColor = A(color, a);
        b.SurroundColors = new[]
        {
          A(color, 0)
        };
        b.CenterPoint = P(x, y);
        b.Blend = new Blend
        {
          Factors = new[]
          {
            0f,
            .08f,
            .35f,
            1f
          },
          Positions = new[]
          {
            0f,
            .27f,
            .62f,
            1f
          }
        };
        g.FillPath(b, path);
      }
    }
  }

  static void Oval(Graphics g, float x, float y, float rx, float ry, float width, Color c, float a, float rot = 0, float sweep = 360)
  {
    if (a <= .002f || rx < .5f || ry < .5f || width <= 0)
      return;
    using (var pen = new Pen(A(c, a), width))
    {
      pen.StartCap = pen.EndCap = LineCap.Round;
      g.DrawArc(pen, x - rx, y - ry, 2 * rx, 2 * ry, rot, sweep);
    }
  }

  static void Line(Graphics g, float x, float y, float x2, float y2, float width, Color c, float a)
  {
    if (a <= 0 || width < .01f)
      return;
    using (var pen = new Pen(A(c, a), width))
    {
      pen.StartCap = pen.EndCap = LineCap.Round;
      g.DrawLine(pen, x, y, x2, y2);
    }
  }

  static void Gem(Graphics g, float x, float y, float r, Color color, float a, float rot = 0, bool star = false)
  {
    if (a < .008f || r < .3f)
      return;
    var n = star ? 10 : 8;
    var pts = new PointF[n];
    for (int i = 0; i < n; i++)
    {
      float angle = rot + Tau * i / n;
      float k = r * ((i % 2 == 0) ? 1 : star ? .49f : .28f);
      pts[i] = P(x + k * Sin(angle), y - k * Cos(angle));
    }

    using (var b = new SolidBrush(A(color, a)))
      g.FillPolygon(b, pts);
    if (r > 5)
    {
      using (var pen = new Pen(A(White, a * .85f), 1.0f))
        g.DrawPolygon(pen, pts);
      Disk(g, x, y, r * .18f, White, a * .85f);
    }
  }

  static void Heart(Graphics g, float x, float y, float r, float rot, Color color, float a)
  {
    if (a <= .01f || r < .3f)
      return;
    using (var path = new GraphicsPath())
    {
      path.AddBezier(0, -.38f, -.61f, -1.28f, -1.58f, -.24f, -.38f, .53f);
      path.AddLine(-.38f, .53f, 0, .86f);
      path.AddBezier(0, .86f, 1.88f, -.35f, .53f, -1.25f, 0, -.38f);
      path.CloseFigure();
      using (var m = new Matrix())
      {
        m.Translate(x, y);
        m.Rotate(rot);
        m.Scale(r, r);
        path.Transform(m);
      }

      using (var b = new SolidBrush(A(color, a)))
        g.FillPath(b, path);
      using (var p = new Pen(A(White, .92f * a), Math.Max(.6f, r * .11f)))
        g.DrawPath(p, path);
    }
  }

  static void Burst(Graphics g, float x, float y, float u, float r, int n, Color color, bool hearts = false)
  {
    if (u < 0 || u >= 1)
      return;
    float k = 1 - (1 - u) * (1 - u), a = 1 - E((u - .46f) / .54f);
    Halo(g, x, y, 40 + 32 * k, color, .6f * (1 - u));
    Oval(g, x, y, 4 + r * k, 4 + r * k, 2.6f - .9f * k, color, a * .74f);
    for (int i = 0; i < n; i++)
    {
      float f = i * Tau / n + Seed(i) * .35f, v = r * (.47f + .53f * Seed(i + 12)), dx = Sin(f) * v, dy = Cos(f) * v;
      float xx = x + dx * k, yy = y + dy * k + 20 * u * u;
      var c = i % 4 == 0 ? White : i % 3 == 0 ? Gold : color;
      Line(g, xx - dx * .2f * (1 - k), yy - dy * .2f * (1 - k), xx, yy, 1.9f, c, .72f * a);
      if (hearts && i % 3 == 1)
        Heart(g, xx, yy, 5.2f + 4 * Seed(i), 40 * Sin(i), Pink, a);
      else
        Gem(g, xx, yy, 1.8f + 4 * Seed(i) * a, c, a, f + u);
    }
  }

  static void Horns(Graphics g, float q, float t, Color c, bool quiet, int gaze = 0)
  {
    if (q <= 0)
      return;
    for (int i = 0; i < 2; i++)
    {
      float x = i == 0 ? 63 : 129, y = 37;
      if (gaze < 0)
      {
        x = i == 0 ? 75 : 128;
        y = 34;
      }

      if (gaze > 0)
      {
        x = i == 0 ? 62 : 113;
        y = 37;
      }

      y += 1.4f * Sin(t * 4 + i);
      float a = q * (.85f + .13f * Sin(t * 7 + i));
      Halo(g, x, y, quiet ? 15 : 24, c, a * .9f);
      Halo(g, x, y, 10, White, a * .85f);
      Gem(g, x, y, 3 + q * (quiet ? 2 : 5), White, a, t * .85f);
      if (!quiet)
        Gem(g, x + 6 * Cos(t * 4 + i), y - 7 - 7 * Sin(t * 6 + i), 2.4f + q, c, .9f * q);
    }
  }

  // The jet has a moving envelope, five independently wrinkled cores and
  // tapered tongues advected along the plume. Only embers use free flight.
  static float Axis(float u, float t)
  {
    return (Sin(10 * u - 8 * t) * 6 + Sin(21 * u - 17 * t) * 3.7f) * u - 6 * Sin(u * 3.142f) - 10 * u * u;
  }

  static float Width(float u, float t, float first, float last, float power)
  {
    float size = (3.1f + (24 + 13 * power) * (float)Math.Pow(u, .76));
    size *= 1 + .17f * Sin(19 * u - 15 * t) + .09f * Sin(41 * u - 26 * t);
    return size * (.34f + .66f * E((u - first) * 19)) * (.06f + .94f * E((last - u) * 6.2f));
  }

  static readonly Color[] flameColors =
  {
    Ink,
    Purple,
    Orchid,
    Color.FromArgb(242, 194, 255),
    Color.FromArgb(255, 249, 255)
  };
  static readonly float[] flameWidths =
  {
    1.03f,
    .87f,
    .63f,
    .39f,
    .165f
  };
  static void Jet(Graphics g, float t, float length, float first, float last, float power, bool soft, Color[] palette = null)
  {
    if (first >= last - .004f)
      return;
    int samples = soft ? 31 : 61;
    var nodes = new PointF[2 * samples];
    float span = last - first;
    float opacity = E(span * 4.8f);
    if (!soft)
      for (int i = 0; i < 8; i++)
      {
        float u = first + span * (i + .7f) / 8;
        Halo(g, length * u, Axis(u, t), 2 * Width(u, t, first, last, power) + 18, Amethyst, .45f * opacity);
      }

    for (int l = 0; l < 5; l++)
    {
      float width = flameWidths[l], a = opacity * (l == 0 ? .93f : l == 2 ? .88f : .99f);
      Color color = (palette ?? flameColors)[l];
      using (var brush = new SolidBrush(A(color, a)))
      {
        if (l < 4)
          for (int i = 0; i < (soft ? 7 : 15); i++)
          {
            float seed = Seed(i + 33 * l), v = Seed(i + 71 * l + 41);
            float progress = Frac(t * (.88f + seed * .32f) + i * .173f + .17f * v + l * .41f);
            float u = first + span * progress;
            float q = E(progress * 7) * E((1 - progress) * 8);
            float size = Width(u, t, first, last, power) * width;
            float side = (i % 2 == 1 ? 1 : -1), x = length * u, y = Axis(u, t) + size * side * (.42f + .29f * v);
            float len = Math.Min(length * (last - u) + 4, length * (.068f + .181f * seed)) * q;
            if (len < 1.3f)
              continue;
            float z = side * size * q * (.66f + .55f * seed), bend = -Math.Abs(z) * (.77f + .39f * v);
            float lift = y + z * (.65f + .31f * Sin(t * 7 + v * 17));
            using (var path = new GraphicsPath())
            {
              path.AddBezier(x - .19f * len, y, x + .05f * len, y + 1.24f * z, x + .29f * len, lift, x + .53f * len, lift);
              path.AddBezier(x + .53f * len, lift, x + .9f * len, lift - .11f * z, x + len, lift + .28f * bend, x + len, lift + bend);
              path.AddBezier(x + len, lift + bend, x + .81f * len, lift + .29f * bend, x + .51f * len, y - .32f * z, x - .19f * len, y);
              g.FillPath(brush, path);
            }
          }

        for (int i = 0; i < samples; i++)
        {
          float u = first + span * i / (samples - 1);
          float w = Width(u, t, first, last, power);
          float center = Axis(u, t) + w * l * .043f * Sin(11 * u - 10 * t);
          float rad = w * width, phase = (23 + 2 * l) * u - 18 * t;
          nodes[i] = P(length * u, center - rad * (1 + .15f * Sin(phase + l) + .093f * Sin(1.65f * phase)));
          nodes[2 * samples - 1 - i] = P(length * u, center + rad * (1 + .14f * Cos(phase - l) + .105f * Cos(phase * 1.52f)));
        }

        g.FillPolygon(brush, nodes);
      }
    }

    for (int i = 0; i < (soft ? 12 : 46); i++)
    {
      float f = Seed(i), u = Frac(t * (.7f + f * .42f) + Seed(i + 74));
      if (u < first || u > last)
        continue;
      float s = i % 2 == 1 ? 1 : -1, x = u * length, y = Axis(u, t) + s * (Width(u, t, first, last, power) + (4 + f * 27) * u) - 19 * u * u;
      float a = E((u - first) * 8) * E((last - u) * 7);
      if (i % 4 == 1)
        Gem(g, x, y, 2.4f + 3.3f * f, Lilac, a, t + i);
      else
        Line(g, x - 4 - 10 * f, y + 1 + 4 * f, x, y, 1.3f + 1.65f * f, i % 3 == 0 ? Orchid : Amethyst, a);
    }
  }

  static void Ball(Graphics g, float t, float length, bool soft, Color[] c)
  {
    float u = C((t - .12f) / .62f), size = E(t / .22f) * (1 - E((t - .72f) / .11f));
    if (size < .01f)
      return;
    float x = length * u, y = -Sin(u * 3.1416f) * 22;
    float r = (11.7f + 2 * Sin(20 * t)) * size;
    for (int i = 15; i > 0; i--)
    {
      float v = u - i * .017f;
      if (v < 0)
        continue;
      float wt = 1 - i / 16f, q = -22 * Sin(v * 3.1416f) + i * .42f * Cos(i * .5f - 17 * t);
      Disk(g, length * v, q, wt * r, c[0], .95f * wt);
      Disk(g, length * v, q, wt * r * .68f, c[2], wt);
      if (!soft && i % 2 != 0)
        Gem(g, length * v, q + (i % 4 == 1 ? -1 : 1) * (7 + i), 3 * wt, c[1], wt, t);
    }

    for (int i = 0; i < 7; i++)
    {
      float sign = i % 2 == 0 ? 1 : -1, l = Math.Min(x, 26 + 23 * Seed(i));
      float h = sign * r * (.93f + .46f * Sin(18 * t + 3.95f * i));
      using (var path = new GraphicsPath())
      using (var brush = new SolidBrush(A(i % 2 == 0 ? c[1] : c[2], .93f * size)))
      {
        path.AddBezier(x + 4, y, x - .28f * l, y + 1.94f * h, x - .64f * l, y + .3f * h, x - l, y + 1.12f * h);
        path.AddBezier(x - l, y + 1.12f * h, x - .77f * l, y + .27f * h, x - .46f * l, y - .1f * h, x + 4, y);
        g.FillPath(brush, path);
      }
    }

    Halo(g, x, y, r * 3.1f, c[1], .85f);
    Disk(g, x, y, r, c[0], 1);
    Disk(g, x + 1, y, r * .84f, c[1], 1);
    Disk(g, x + 2, y, r * .57f, c[3], 1);
    Gem(g, x + 1, y, r * .79f, White, 1, t);
  }

  static void Fire(Graphics g, Dragon d)
  {
    bool ball = d.spell == Spell.Spark;
    float t = d.age;
    float attack = E((t - .11f) / .37f), release = E((t - 1.71f) / .51f);
    float power = ball ? C(1 - t * 2) : C(1 - release);
    // Six distinct mouth pivots from the left and right gaze frames.
    float x = d.left ? (d.aim > 33 ? 80 : d.aim < -33 ? 73.5f : 74.5f) : (d.aim > 33 ? 117 : 120.5f);
    float y = d.aim > 33 ? 108 : d.left ? (d.aim < -33 ? 97 : 103) : (d.aim < -33 ? 94 : 99.5f);
    float hit = ball ? .74f : 1.86f, dist = d.reach * (ball ? .81f : 1);
    Horns(g, power, t, Amethyst, d.soft, t < .11f ? 0 : d.left ? -1 : 1);
    var state = g.Save();
    g.TranslateTransform(x, y);
    if (d.left)
      g.ScaleTransform(-1, 1);
    g.RotateTransform((float)(Math.Atan2(d.aim, dist) * 360 / Tau));
    if (ball)
      Ball(g, t, dist, d.soft, Palette(d));
    else
      Jet(g, t, dist, release, attack, d.power * (d.poweredByMana ? 1 : .78f), d.soft, Palette(d));
    if (t > .10f && power > 0)
    {
      Disk(g, 0, 0, 2.6f, Ink, power);
      Halo(g, 0, 0, 16, Purple, .89f * power);
      Disk(g, 0, 0, 3.1f, Lilac, power);
      Gem(g, 0, 0, 6 * power, White, power, t);
    }

    float ring = E(t / .27f) * (1 - E((t - hit) / .32f));
    if (!d.soft)
    {
      for (int i = 0; i < 3; i++)
        Oval(g, dist, -2, 22, 22, 1.4f, Amethyst, ring * .73f, 120 * i + 80 * t, 79);
      Gem(g, dist, -2, 8 + 2 * Sin(7 * t), Orchid, ring, t);
    }

    Burst(g, dist, -2, (t - hit) / .8f, 43, d.soft ? 7 : 20, Amethyst);
    if (d.bonus && t > hit)
    {
      float u = (t - hit) / 1.86f, a = E(u / .17f) * (1 - E((u - .61f) / .39f));
      Burst(g, dist - 8, -10, u, 58, d.soft ? 10 : 26, Pink, true);
      float rise = E(u / .46f);
      float lift = -10 - 26 * rise;
      float scale = rise * (1 + .08f * Sin(t * 14));
      Halo(g, dist - 6, lift, 43 * scale, Pink, a * .7f);
      Heart(g, dist - 6, lift, 22 * scale, 7 * Sin(6 * t), Pink, a);
      for (int i = 0; i < 16; i++)
      {
        float f = i * Tau / 16, xx = Sin(f);
        xx = xx * xx * xx * 39;
        float yy = -(13 * Cos(f) - 5 * Cos(2 * f) - 2 * Cos(3 * f) - Cos(4 * f)) * 2.36f;
        Gem(g, dist - 6 + xx * scale, lift + yy * scale, 3.7f, i % 2 == 1 ? Gold : Orchid, a, t);
      }
    }

    g.Restore(state);
  }

  static void Charge(Graphics g, Dragon d)
  {
    float t = (d.now - d.charging) * .001f, p = d.progress, q = .38f + .62f * p;
    Color color = t >= 2.3f ? Pink : Amethyst;
    Horns(g, q, t, color, d.soft);
    float x = 96, y = 106;
    for (int i = 0; i < (d.soft ? 6 : 14); i++)
    {
      float f = Seed(i) * Tau + t * 2, k = Frac(t * 1.34f + i * .24f);
      float r = (1 - k) * 37 + 6;
      Gem(g, x + r * Cos(f), y + r * Sin(f) * .6f, 2.5f, color, k * q, f);
    }

    Halo(g, x, y, 15 + 9 * p, color, .9f * q);
    Disk(g, x, y, 2 + 5 * p, color, q);
    Gem(g, x, y, 3 + 6 * p, White, q, t * 4);
    if (t >= 2.3f)
      for (int i = 0; i < 3; i++)
        Line(g, 138 + 6 * i, 54 + 3 * i, 140 + 10 * i, 48 + 3 * i, 2.5f, Pink, .83f);
  }

  static void Sneeze(Graphics g, Dragon d)
  {
    float t = d.age;
    Horns(g, E(t / .42f) * (1 - E((t - .71f) / .32f)), t, Orchid, d.soft);
    if (t < .66f)
    {
      for (int i = 0; i < 3; i++)
        Line(g, 137 + i * 6, 58 + i * 4, 142 + i * 8, 50 + i * 4, 2.1f, Pink, E(t / .4f));
      return;
    }

    var state = g.Save();
    g.TranslateTransform(96, 105);
    if (d.left)
      g.ScaleTransform(-1, 1);
    float reach = Math.Min(d.reach, 227);
    Burst(g, 9, 0, (t - .66f) / .5f, 31, 12, Purple);
    for (int k = 0; k < 3; k++)
    {
      float u = (t - .66f - k * .172f) / 1.42f;
      if (u < 0 || u > 1)
        continue;
      float x = (1 - (1 - u) * (1 - u)) * reach * .95f + 8, y = -u * u * (70 - k * 6) + 4 * Sin(u * 6 + k);
      float r = (8 + u * 23) * (1 - k * .125f), a = E(u * 9) * (1 - E((u - .44f) / .56f));
      var c = k == 0 ? Purple : k == 1 ? Orchid : Lilac;
      for (int j = 0; j < (d.soft ? 12 : 22); j++)
      {
        float b = Tau * j / (d.soft ? 12 : 22), v = Sin(b * 4 + t * 11) * 1.8f;
        Disk(g, x + (r * .59f + v) * Cos(b), y + (r + v) * Sin(b), r * (.24f + .09f * Seed(j + k)), c, .52f * a);
      }

      Oval(g, x, y, r * .56f, r, 1.6f, Lilac, a * .89f);
      for (int m = 0; m < 6; m++)
        Gem(g, x + (r + 6) * Sin(m * 2 + t), y + (r + 8) * Cos(m * 2 + t), 2 + 3 * Seed(m), m % 3 == 0 ? White : Amethyst, a, t + m);
    }

    g.Restore(state);
  }

  static PointF Project(float x, float y, float r)
  {
    float q = (float)Math.Sqrt(x * x + y * y);
    float s = q < .0001f ? 1 : r * Sin(Math.Min(q, 1.63f)) / q;
    return P(96 + s * x, 108 + s * y);
  }

  static void Wave(Graphics g, float x, float y, float u, float size, Color c, bool soft)
  {
    if (u < 0 || u > 1)
      return;
    float r = (float)Math.Sqrt(u) * size, a = (1 - u) * (1 - u);
    Halo(g, x, y, 50, c, .8f * a);
    Oval(g, x, y, r, r, 4.5f - 3 * u, c, a);
    Oval(g, x, y, r * .8f, r * .8f, 1.5f, White, a);
    if (!soft)
      Burst(g, x, y, u * 1.23f, 30, 12, c);
  }

  static void Guard(Graphics g, Dragon d)
  {
    float t = d.age, q = E(t / .45f) * E(d.remaining / .61f);
    if (q < .001f)
      return;
    float r = 98 * (.62f + .38f * q) + 1.5f * Sin(t * 3);
    var state = g.Save();
    using (var path = new GraphicsPath())
    {
      path.AddEllipse(96 - r, 108 - r, r * 2, r * 2);
      g.SetClip(path, CombineMode.Intersect);
      using (var b = new PathGradientBrush(path))
      {
        b.CenterColor = A(Aqua, 0);
        b.SurroundColors = new[]
        {
          A(Amethyst, q * .44f)
        };
        b.Blend = new Blend
        {
          Factors = new[]
          {
            0f,
            .6f,
            .94f,
            1f
          },
          Positions = new[]
          {
            0f,
            .13f,
            .3f,
            1f
          }
        };
        g.FillPath(b, path);
      }
    }

    // A spherical projection keeps the face clear while compressing the
    // cells at the rim and following the travelling scan line.
    float a = d.soft ? .32f : .259f;
    var vertices = new PointF[6];
    for (int i = -4; i <= 4; i++)
    {
      for (int j = -5; j <= 5; j++)
      {
        float x = a * 1.73205f * (i + .5f * (j & 1)) + .05f * Sin(t), y = a * 1.5f * j + .08f * Cos(t);
        float m = x * x + y * y;
        if (m > 3.1f)
          continue;
        float brightness = E((m - .09f) / 1.65f);
        float band = Frac((y + 1.6f) * .22f - t * .38f);
        float flash = E(1 - Math.Abs(band - .49f) * 14);
        float opacity = q * (.025f + .4f * brightness + .16f * flash);
        if (m < .22f)
          continue;
        for (int k = 0; k < 6; k++)
          vertices[k] = Project(x + a * Sin(k * Tau / 6), y + a * Cos(k * Tau / 6), r);
        using (var pen = new Pen(A((i + j) % 3 == 0 ? Aqua : White, opacity), .95f))
          g.DrawPolygon(pen, vertices);
        if (flash > .01f)
          using (var b = new SolidBrush(A(Aqua, .19f * flash * q)))
            g.FillPolygon(b, vertices);
      }
    }

    g.Restore(state);
    Oval(g, 96, 108, r, r, 5, Ink, q * .43f);
    Oval(g, 96, 108, r, r, 2.5f, Aqua, q * .84f);
    Oval(g, 96, 108, r - 2.6f, r - 2.6f, 1.2f, White, q);
    for (int i = 0; i < 6; i++)
    {
      float rot = 60 * i + t * 22;
      Oval(g, 96, 108, r + 5, r + 5, 1.4f, Amethyst, q * .92f, rot, 33);
      float f = rot * Tau / 360;
      Gem(g, 96 + (r + 5) * Cos(f), 108 + (r + 5) * Sin(f), 5, i % 2 == 0 ? White : Aqua, q, f);
    }

    for (int k = 0; k < 3; k++)
    {
      float u = t - 1.21f - 2.5f * k;
      if (u < -.85f || u > 1.06f)
        continue;
      float side = k == 1 ? -1 : 1;
      float f = k == 2 ? .19f : -.69f;
      float x = 96 + side * Cos(f) * r, y = 108 + Sin(f) * r;
      float xa = x + side * Math.Abs(u) * 128, ya = y + u * (u < 0 ? 115 : -93);
      float alpha = E((u + .85f) / .15f) * (1 - E((u - .12f) / .42f));
      var hue = u >= 0 ? Aqua : Gold;
      for (int j = 10; j >= 1; j--)
      {
        float s = j * .014f, v = u - s;
        if (u * v < 0)
          continue;
        Disk(g, x + side * Math.Abs(v) * 128, y + v * (v < 0 ? 115 : -93), (11 - j) * .61f, hue, (1 - j * .08f) * alpha);
      }

      Halo(g, xa, ya, 23, hue, alpha * .87f);
      Gem(g, xa, ya, 9, hue, alpha, 9 * t, true);
      Wave(g, x, y, u, 65, Aqua, d.soft);
    }

    Wave(g, d.impact.X, d.impact.Y, (d.now - d.stamp) / 1040f, 100, Orchid, d.soft);
  }

  static void Comets(Graphics g, Dragon d)
  {
    float t = d.age, home = d.recall < 0 ? 0 : C((d.now - d.recall) / 790f);
    float s = E(t / .38f) * (1 - E((home - .63f) / .37f));
    float a = E(t / .17f) * E(d.remaining / .38f);
    for (int i = 0; i < 3; i++)
    {
      float time = t * (i == 0 ? 3.7f : i == 1 ? 3.45f : 4.09f) + i * Tau / 3;
      var c = i == 0 ? Gold : i == 1 ? Orchid : Aqua;
      float rad = (36 + 7 * i + 6 * Sin(t * 3 + i)) * s, tilt = .74f * i + t * .41f;
      int trail = d.soft ? 6 : 16;
      float px = 0, py = 0;
      for (int k = trail; k >= 0; k--)
      {
        float f = time - k * .077f;
        float len = rad * Cos(f), dy = rad * .68f * Sin(f);
        PointF delta = d.Trail(k);
        float x = len * Cos(tilt) - dy * Sin(tilt) + delta.X * s;
        float y = len * Sin(tilt) + dy * Cos(tilt) + delta.Y * s;
        float fade = 1 - k / (float)trail;
        if (k < trail)
          Line(g, x, y, px, py, .35f + fade * 3.3f, c, fade * a * .91f);
        px = x;
        py = y;
        if (k % 4 == 2)
          Gem(g, x, y, fade * 4.1f, White, fade * .83f * a, t + .1f * k);
        if (k != 0)
          continue;
        if (s > .03f)
        {
          float r = 9 + 1.4f * Sin(f);
          Halo(g, x, y, 24, c, .95f * a * s);
          Gem(g, x, y, r + 1.6f, i == 0 ? Color.DarkOrange : Ink, s * a, -f, true);
          Gem(g, x, y, r, c, a * s, -f, true);
        }
      }
    }

    if (d.recall >= 0)
      Burst(g, 0, 0, (d.now - d.recall - 685) / 890f, 61, d.soft ? 8 : 22, Gold);
  }

  static void Glyph(Graphics g, float x, float y, float radius, float q, float time, bool solid)
  {
    if (q <= .004f)
      return;
    float r = radius * (.38f + .62f * q);
    Color c = solid ? Amethyst : Lilac;
    Halo(g, x, y, r + 8, c, .31f * q);
    Oval(g, x, y, r, r, 3.7f, Ink, .4f * q);
    Oval(g, x, y, r, r, 1.65f, c, .98f * q);
    Oval(g, x, y, .94f * r, .94f * r, .94f, White, q);
    for (int i = 0; i < 8; i++)
    {
      float angle = Tau * i / 8 + time * 1.35f, f = angle + Tau * .375f;
      float xx = x + r * Cos(angle), yy = y + r * Sin(angle);
      if (solid)
        Line(g, xx, yy, x + r * Cos(f), y + r * Sin(f), .95f, Lilac, q * .72f);
      Gem(g, xx, yy, i % 2 == 0 ? 7 : 4, i % 2 == 0 ? Aqua : Orchid, q, angle);
      Oval(g, x, y, r + 5, r + 5, 1.5f, Amethyst, q * .87f, 45 * i - time * 110, 31);
    }
  }

  static void Warp(Graphics g, Dragon d, bool target)
  {
    float t = d.age;
    if (target)
    {
      float glow = E(t / .35f);
      Glyph(g, 96, 107, 64, glow, t, true);
      Gem(g, 96, 107, 17, Amethyst, glow, t);
      Gem(g, 96, 107, 9, White, glow, t);
      Oval(g, 96, 107, 74, 74, 2.8f, Aqua, glow, -90, 359 * E(t / 1.83f));
      return;
    }

    float a = t < 2.17f ? E((t - 1.36f) / .39f) : 1 - E((t - 2.49f) / .68f);
    Horns(g, E(t / .32f) * E(d.remaining / .64f), t, Aqua, d.soft);
    if (a < .001f)
      return;
    Glyph(g, 96, 109, 86, a, t, t < 2.22f);
    float rise = E((t - 1.56f) / .63f), land = E((t - 2.26f) / .67f);
    float y = 186 - 154 * (rise - land);
    for (int i = 0; i < 3; i++)
      Oval(g, 96, y - i * 7, 69 - i * 7, 11, 1.7f, i == 1 ? White : Aqua, a * .85f);
    for (int i = 0; i < (d.soft ? 9 : 28); i++)
    {
      float x = 96 + (Seed(i) - .5f) * 144, dy = Frac(t * 1.4f + Seed(i + 31));
      float yy = y + (t > 2.17f ? -1 : 1) * dy * 69;
      Line(g, x, yy, x, yy - 8 * Seed(i + 42), 1.3f, Aqua, a * (1 - dy));
      Gem(g, x, yy, 3 + 3 * Seed(i), White, a * (1 - dy), t);
    }

    Burst(g, 96, 110, (t - 2.26f) / .94f, 95, 16, Amethyst);
  }

  // Fold the outer joints in when the companion is near the desktop edge.
  // Keep the root anchored at the shoulder and keep stroke widths intact.
  internal static float WingSpan(Dragon d, bool left)
  {
    if (d.box.Width <= 0 || d.desktop.Width <= 0)
      return 1;
    float x = d.box.Left + d.box.Width * .5f;
    float room = (left ? x - d.desktop.Left : d.desktop.Right - x) * 192f / d.box.Width;
    return Dragon.Cap((room - 34) / 164, .32f, 1);
  }

  static PointF Joint(float x, float y, float span)
  {
    return P(26 + (x - 26) * span, y);
  }

  static void Wing(Graphics g, float t, float open, bool soft, float span)
  {
    float wave = Sin(t * 3.2f) * open, w = 1 - .061f * wave;
    // One shoulder, a moving wrist and three flexible membrane spans.
    PointF root = P(26, 132), wrist = Joint(44 + 55 * open * w, 107 - 68 * open + 9 * wave, span);
    PointF spur = P(wrist.X + 9, wrist.Y - 8);
    PointF apex = Joint(50 + 131 * open * w, 132 - 50 * open + 17 * wave, span);
    PointF mid = Joint(56 + 81 * open * w, 152 - 18 * open + 14 * wave, span);
    PointF inner = Joint(50 + 45 * open, 165 - 6 * open + 9 * wave, span);
    PointF end = Joint(33 + 21 * open, 154 + wave * 5, span);
    var ends = new[]
    {
      end,
      inner,
      mid,
      apex
    };
    for (int i = 0; i < 3; i++)
    {
      var a = ends[i];
      var b = ends[i + 1];
      PointF c1 = P(a.X + (b.X - a.X) * .28f, a.Y - (20 + i * 12) * open);
      PointF c2 = P(a.X + (b.X - a.X) * .64f, b.Y - (20 - i * 4) * open);
      using (var path = new GraphicsPath())
      {
        path.AddBezier(wrist, P(wrist.X - 14 + i * 8, wrist.Y + 30), P(a.X - 10, a.Y - 26), a);
        path.AddBezier(a, c1, c2, b);
        if (i == 2)
          path.AddBezier(b, P(b.X - 14 * span, b.Y - 25), P(wrist.X + 27 * open * span, wrist.Y + 11), wrist);
        else
          path.AddBezier(b, P(b.X - 10, b.Y - 26), P(wrist.X - 6 + i * 8, wrist.Y + 30), wrist);
        using (var brush = new LinearGradientBrush(wrist, P(wrist.X + 25, 165), A(Color.FromArgb(255, 245, 255), open * .99f), A(Amethyst, open * .75f)))
        {
          brush.InterpolationColors = new ColorBlend
          {
            Colors = new[]
            {
              A(White, .98f * open),
              A(Lilac, .89f * open),
              A(Amethyst, .83f * open),
              A(Aqua, .79f * open)
            },
            Positions = new[]
            {
              0f,
              .29f,
              .74f,
              1f
            }
          };
          g.FillPath(brush, path);
        }

        using (var pen = new Pen(A(Ink, open * .87f), 2))
          g.DrawPath(pen, path);
        using (var pen = new Pen(A(White, open * .88f), 1.45f))
          g.DrawBezier(pen, a, c1, c2, b);
      }
    }

    using (var path = new GraphicsPath())
    {
      path.AddBezier(root, P(64, 117), P(wrist.X - 24, wrist.Y + 27), wrist);
      path.AddBezier(wrist, P(wrist.X + 27 * open * span, wrist.Y + 11), P(apex.X - 14 * span, apex.Y - 25), apex);
      using (var pen = new Pen(A(Ink, open), 7.1f))
      {
        pen.LineJoin = LineJoin.Round;
        g.DrawPath(pen, path);
      }

      using (var pen = new Pen(A(Frost, open), 4.1f))
      {
        pen.LineJoin = LineJoin.Round;
        g.DrawPath(pen, path);
      }
    }

    using (var rib = new Pen(A(White, open * .88f), 1.7f))
    {
      for (int i = 0; i < 3; i++)
        g.DrawBezier(rib, wrist, P(wrist.X - 14 + i * 8, wrist.Y + 30), P(ends[i].X - 10, ends[i].Y - 26), ends[i]);
    }

    Line(g, wrist.X, wrist.Y, spur.X, spur.Y, 2.5f, Lilac, open);
    Halo(g, wrist.X, wrist.Y, 16, Purple, open);
    Gem(g, wrist.X, wrist.Y, 8, Aqua, open, t * .25f);
    for (int i = 0; i < 4; i++)
    {
      Gem(g, ends[i].X, ends[i].Y, 4 + 2 * Sin(t * 4 + i), i % 2 == 0 ? White : Lilac, open, .3f);
    }

    if (!soft)
      for (int i = 0; i < 19; i++)
      {
        float age = Frac(t * (.39f + Seed(i) * .32f) + Seed(i + 29));
        float x = 26 + (35 + open * (Seed(i + 47) * 109 + 4 * Cos(4 * t + i))) * span;
        float y = 167 - age * (112 + 51 * Seed(i + 51));
        Gem(g, x, y, 2.2f + 3 * Seed(i + 11), i % 3 == 0 ? Aqua : White, open * Sin(age * 3.14f), i + .71f * t);
      }
  }

  internal static void Behind(Graphics g, Dragon d)
  {
    if (d.spell == Spell.Twins)
    {
      LittleOnes(g, d, true);
      return;
    }

    if (d.Changing)
    {
      Transform(g, d, true);
      return;
    }

    if (d.spell == Spell.Nova)
    {
      Nova(g, d, true);
      return;
    }

    if (d.spell != Spell.Awaken)
      return;
    float open = E((d.age - .29f) / .7f) * E(d.remaining / .71f);
    if (open < .002f)
      return;
    for (int i = 0; i < 2; i++)
    {
      var state = g.Save();
      g.TranslateTransform(96, 0);
      if (i == 0)
        g.ScaleTransform(-1, 1);
      float span = Math.Min(WingSpan(d, i == 0), Math.Max(.7f, WingSpan(d, i != 0)));
      Wing(g, d.age, open, d.soft, span);
      g.Restore(state);
    }
  }

  static void Awaken(Graphics g, Dragon d)
  {
    float t = d.age, q = E((t - .45f) / .5f) * E(d.remaining / .61f);
    Burst(g, 96, 112, (t - .29f) / .94f, 115, d.soft ? 11 : 32, Lilac);
    Horns(g, E(t / .5f) * E(d.remaining / .45f), t, Purple, d.soft);
    if (t < .85f || d.remaining < .48f)
      return;
    // Eye light is limited to two pinpoints so her original pupils remain visible.
    for (int i = 0; i < 2; i++)
    {
      float x = i == 0 ? 84 : 108;
      Halo(g, x, 93, 8, Purple, .83f * q);
      Gem(g, x - 1.4f, 91, 2.5f + .5f * Sin(4 * t), White, q, t);
    }

    float y = 23 + 2.6f * Sin(t * 2.5f);
    Halo(g, 96, y - 5, 20, Lilac, .84f * q);
    Gem(g, 96, y - 4, 10, Amethyst, q, t * .33f);
    for (int i = 0; i < 2; i++)
    {
      float s = i == 0 ? -1 : 1;
      for (int j = 1; j <= 3; j++)
      {
        float x = 96 + s * (16 + 13 * (j - 1)), h = y + j * j * 1.9f - 7;
        Line(g, x - s * 12, h - (j * 2 - 1) * 1.9f, x, h, 1.2f, Amethyst, q);
        Gem(g, x, h, 6.7f - j, Aqua, q, t);
      }
    }

    for (int i = 0; i < (d.soft ? 6 : 16); i++)
    {
      float f = t * 1.94f + i * Tau / 16;
      if (Sin(f) < .08f)
        continue;
      float x = 96 + 83 * Cos(f), yy = 169 + 16 * Sin(f) - 16 * Frac(t * .72f + i * .29f);
      Gem(g, x, yy, 2 + 3.4f * Seed(i), i % 2 == 0 ? Amethyst : Orchid, q, t);
    }
  }

  static void Typing(Graphics g, Dragon d)
  {
    if (!d.RhythmScene)
      return;
    float lag = (d.now - d.lastBeat) * .001f, t = d.now * .001f;
    float q = 1 - E((lag - .57f) / .87f);
    bool quiet = d.rhythmOnly;
    float strength = d.strength / 7f;
    Horns(g, (quiet ? .29f : .35f + .48f * strength) * q, t, Amethyst, quiet || d.soft);
    if (quiet)
    {
      // Busy states and their speech boxes keep their own pose and timing.
      float age = C(lag / .58f);
      Gem(g, d.beats % 2 == 1 ? 42 : 150, 137 - 18 * age, 3.8f, Amethyst, .78f * (1 - age), t * 2);
      if (!d.soft && d.now - d.bonusAt < 840)
      {
        float u = (d.now - d.bonusAt) / 840f;
        Heart(g, 145, 73 - 15 * u, 5.4f, 10, Pink, Sin(u * 3.14f));
      }

      return;
    }

    if (lag < 1.22f)
    {
      float x = d.beats % 2 == 1 ? 74 : 119;
      Halo(g, x, 150, 16 + strength * 8, Orchid, q * .83f);
      Gem(g, x, 150, 6.5f - 4 * C(lag / .27f), White, q, 8 * t);
      int count = d.soft ? 3 : 4 + (int)(strength * 4);
      for (int i = 0; i < count; i++)
      {
        float u = C((lag + Seed(i) * .21f) / .63f);
        float xx = x + (Seed(i + 4) - .5f) * 42 * u;
        float y = 147 - 34 * u + 13 * u * u - 7 * Seed(i);
        Gem(g, xx, y, 2 + 2 * Seed(i + 6), i % 2 == 0 ? Amethyst : Gold, q * (1 - u), t * 4 + i);
      }

      if (strength > .55f && !d.soft)
      {
        for (int i = 0; i < 2; i++)
        {
          float s = i == 0 ? -1 : 1, dx = 96 + 49 * s;
          float a = Frac(t * 3 + i * .6f);
          Line(g, dx, 145 - 12 * a, dx + s * (5 + 5 * a), 140 - 15 * a, 1.65f, Amethyst, q * (1 - a));
        }
      }
    }

    int stars = d.spell == Spell.Demo ? Math.Min(5, d.beats / 2) : d.book.Stars;
    float visibility = E((2.58f - lag) / .56f);
    for (int i = 0; i < stars; i++)
    {
      float x = 96 + (i - 2) * 15, y = 18 + Math.Abs(i - 2) * 2 + 1.4f * Cos(3 * t + i);
      Color c = stars == 5 ? Pink : Gold;
      if (!d.soft)
        Halo(g, x, y, 10, c, visibility * .72f);
      Gem(g, x, y, 5.5f, c, visibility, t * .86f, true);
    }

    if (d.spell == Spell.Demo && d.beats == 10)
      Gem(g, 96, 24, 10, Gold, q, t);
    if (!d.soft && d.now - d.bonusAt < 830)
      Burst(g, 96, 25, (d.now - d.bonusAt) / 830f, 37, 14, Pink, true);
    if (d.beats >= 9 && lag >= 1.67f && lag < 2.37f)
      Burst(g, 96, 129, (lag - 1.67f) / .71f, 44, d.soft ? 5 : 13, Gold);
  }

  static void Petting(Graphics g, Dragon d)
  {
    float t = d.age, a = E(t / .4f) * E(d.remaining / .56f);
    float offset = d.Nuzzle && t > .79f && t < 1.86f ? d.petSide * 4 * Sin((t - .79f) * Tau / 1.07f) : 0;
    for (int i = 0; i < 2; i++)
    {
      float x = (i == 0 ? 74 : 118) + offset;
      Halo(g, x, 103, 10, Pink, .49f * a);
      for (int k = 0; k < 3; k++)
        Line(g, x - 3 + 3 * k, 101, x - 2 + 3 * k, 104, 1.2f, Pink, a * .9f);
    }

    int count = d.Nuzzle ? 5 : 3;
    for (int i = 0; i < count; i++)
    {
      float u = C((t - .35f * i) / 1.04f);
      float x = 96 + (i % 2 == 0 ? -1 : 1) * (54 + 18 * u + 6 * Cos(4 * t + i));
      float y = 91 - 67 * u;
      Heart(g, x, y, 6 + 3 * Seed(i), i % 2 == 0 ? -16 : 18, Pink, a * Sin(u * 3.14f));
    }
  }

  static void Tail(Graphics g, Dragon d)
  {
    float t = d.age, q = E(t / .21f) * E(d.remaining / .47f);
    for (int i = 0; i < 3; i++)
    {
      float v = Frac(t * 1.66f + i * .21f);
      float x = 137 + 9 * v;
      Oval(g, x, 166, 10 + 7 * v, 14 + 11 * v, 1.9f, Amethyst, q * (1 - v), -46, 80);
    }

    for (int i = 0; i < 3; i++)
    {
      float x = 46 - 6 * i;
      Line(g, x, 59 + 6 * i, x - 6 - i * 3, 52 + 7 * i, 2.1f, Orchid, q);
    }

    Halo(g, 75, 103, 11, Pink, q * .74f);
    Halo(g, 118, 103, 11, Pink, q * .74f);
    Heart(g, 145, 142 - 16 * t, 7 + 1.1f * Sin(t * 8), 16, Pink, q);
  }

  internal static void Front(Graphics g, Dragon d)
  {
    if (d.Festive(d.now) && !d.Casting)
      Victory(g, d);
    if (d.spell == Spell.None)
      Streak(g, d);
    if (d.Fumbled)
    {
      Ash(g, d);
      return;
    }

    if (d.Changing)
    {
      Transform(g, d, false);
      return;
    }

    if (d.horn >= 0)
    {
      float x = d.horn == 0 ? 63 : 129;
      float q = .82f + .14f * Sin(d.now * .008f);
      Halo(g, x, 37, 16, Lilac, q);
      Gem(g, x, 37, 6, White, q, d.now * .002f);
      return;
    }

    if (d.charging >= 0)
    {
      Charge(g, d);
      return;
    }

    switch (d.spell)
    {
      case Spell.Spark:
      case Spell.Breath:
        Fire(g, d);
        break;
      case Spell.Twins:
        LittleOnes(g, d, false);
        break;
      case Spell.Ink:
        Brush(g, d);
        break;
      case Spell.Frost:
        Ice(g, d);
        break;
      case Spell.Shower:
        Shower(g, d);
        break;
      case Spell.Nova:
        Nova(g, d, false);
        break;
      case Spell.Sneeze:
        Sneeze(g, d);
        break;
      case Spell.Guard:
        Guard(g, d);
        break;
      case Spell.Comets:
        if (d.recall < 0)
          Horns(g, .42f * E(d.age / .5f), d.age, Gold, true);
        break;
      case Spell.Warp:
        Warp(g, d, false);
        break;
      case Spell.Awaken:
        Awaken(g, d);
        break;
      case Spell.Tail:
        Tail(g, d);
        break;
      case Spell.Cuddle:
        Petting(g, d);
        break;
      case Spell.Stretch:
        Burst(g, 96, 95, (d.age - .36f) / 1.14f, 91, d.soft ? 5 : 16, Gold);
        break;
      default:
        Typing(g, d);
        break;
    }
  }

  internal static void Remote(Graphics g, Dragon d)
  {
    if (d.spell == Spell.Comets)
      Comets(g, d);
    if (d.spell == Spell.Ink)
      DrawInk(g, d);
    if (d.spell == Spell.Warp && !d.warped)
      Warp(g, d, true);
  }
}
