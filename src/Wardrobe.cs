using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// This is a runtime fabric shader for alternate action poses. It uses the
// sprite's existing light and shadow, preserves its contour and leaves skin,
// eyes, props and the white dragon tail outside the fabric mask.
sealed partial class Skin
{
  internal int outfit, ornament;
  static readonly Color[] shades =
  {
    Color.White,
    Color.FromArgb(255, 151, 190),
    Color.FromArgb(102, 173, 245),
    Color.FromArgb(63, 51, 130)
  };
  readonly Strip wardrobe = new Strip("wardrobe", new Rectangle[] { new Rectangle(90, 9, 227, 343), new Rectangle(435, 9, 228, 343), new Rectangle(784, 9, 228, 343), new Rectangle(1131, 9, 226, 343), new Rectangle(90, 371, 227, 343), new Rectangle(434, 371, 229, 343), new Rectangle(784, 371, 228, 343), new Rectangle(1130, 371, 229, 343), new Rectangle(90, 732, 227, 344), new Rectangle(434, 732, 229, 344), new Rectangle(784, 732, 228, 344), new Rectangle(1130, 732, 228, 344) });
  bool IsDress(int n)
  {
    return outfit > 0 && (n < 16 || n >= 64 && n <= 70);
  }

  void Dress(Graphics g, int n)
  {
    int c = n == 65 || n == 67 ? 1 : n == 66 ? 2 : n == 68 ? 3 : 0;
    wardrobe.Paint(g, (outfit - 1) * 4 + c, 170, 200);
    if (n < 16)
    {
      float dx = (float)Math.Sin(n * Math.PI / 8) * 2.5f, dy = -(float)Math.Cos(n * Math.PI / 8) * 2.1f;
      for (int i = 0; i < 2; i++)
      {
        float x = i == 0 ? 81.3f : 105.7f;
        var state = g.Save();
        using (var clip = new GraphicsPath())
        {
          clip.AddEllipse(x - 6.1f, 88.5f, 12.2f, 12);
          g.SetClip(clip);
        }

        using (var b = new SolidBrush(Color.FromArgb(244, 233, 240, 255)))
          g.FillEllipse(b, x - 7, 88, 14, 13);
        using (var grad = new LinearGradientBrush(new PointF(x, 88 + dy), new PointF(x, 101 + dy), Color.FromArgb(55, 40, 111), Color.FromArgb(203, 185, 255)))
          g.FillEllipse(grad, x - 5.3f + dx, 87.6f + dy, 10.6f, 12.2f);
        g.FillEllipse(Brushes.White, x - 1.5f + dx, 89.5f + dy, 3.6f, 3.6f);
        g.Restore(state);
      }
    }
  }

  static float Limit(float f)
  {
    return Math.Min(1, Math.Max(0, f));
  }

  void Shade(Bitmap b, int n)
  {
    if (outfit == 0 || IsDress(n) || n >= 164 && n < 170)
      return;
    var tint = shades[outfit];
    int w = b.Width, h = b.Height;
    var rect = new Rectangle(0, 0, w, h);
    var bits = b.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
    try
    {
      byte[] row = new byte[w * 4];
      float sx = 192f / w, sy = 208f / h;
      for (int y = (int)(h * .53); y < h; y++)
      {
        float py = y * sy;
        var src = IntPtr.Add(bits.Scan0, y * bits.Stride);
        Marshal.Copy(src, row, 0, row.Length);
        for (int x = 0; x < w; x++)
        {
          int k = x * 4, alpha = row[k + 3];
          if (alpha < 130 || row[k] + 4 < row[k + 2] || row[k + 1] < 82 || row[k] - row[k + 1] > 85)
            continue;
          float px = x * sx;
          float width = py < 127 ? 16 : py < 149 ? 31 : py < 180 ? 43 : 38;
          float edge = Limit((width + 5 - Math.Abs(px - 96)) * .14f);
          float fade = Limit((py - 111) / 12) * Limit((202 - py) / 12);
          if (px > 124 && py > 148)
            edge *= Limit((132 - px) * .125f);
          if (n >= 20 && n <= 23 && py > 137 && py < 166)
            edge *= .12f;
          float f = edge * fade * (outfit == 3 ? .88f : .73f);
          float lum = (row[k] + row[k + 1] + row[k + 2]) / (3f * 255);
          row[k] = (byte)Math.Min(alpha, row[k] * (1 - f) + tint.B * lum * f);
          row[k + 1] = (byte)Math.Min(alpha, row[k + 1] * (1 - f) + tint.G * lum * f);
          row[k + 2] = (byte)Math.Min(alpha, row[k + 2] * (1 - f) + tint.R * lum * f);
        }

        Marshal.Copy(row, 0, src, row.Length);
      }
    }
    finally
    {
      b.UnlockBits(bits);
    }
  }

  static void Flower(Graphics g, float x, float y)
  {
    using (var fill = new SolidBrush(Color.FromArgb(255, 174, 206)))
    using (var line = new Pen(Color.FromArgb(137, 63, 120), .9f))
    {
      for (int k = 0; k < 5; k++)
      {
        double a = k * Math.PI * .4;
        float xx = x + 4 * (float)Math.Cos(a), yy = y + 4 * (float)Math.Sin(a);
        g.FillEllipse(fill, xx - 3.4f, yy - 3.4f, 6.8f, 6.8f);
        g.DrawEllipse(line, xx - 3.4f, yy - 3.4f, 6.8f, 6.8f);
      }
    }

    g.FillEllipse(Brushes.Gold, x - 2.2f, y - 2.2f, 4.4f, 4.4f);
  }

  void HairAdornment(Graphics g, int n)
  {
    if (ornament == 0 || n >= 164 && n < 170)
      return;
    float x = 96, y = 54;
    if (n >= 72 && n < 88)
      y += 6;
    if (n >= 96 && n <= 100)
      y -= n == 98 ? 25 : 9;
    if (n >= 152 && n <= 155)
      y += 9;
    if (n == 46)
      y -= 13;
    if (ornament == 1)
    {
      Flower(g, x - 27, y + 9);
      Flower(g, x - 17, y + 5);
    }
    else if (ornament == 2)
    {
      using (var path = new GraphicsPath())
      {
        path.AddPolygon(new[] { new PointF(x - 12, y), new PointF(x - 16, y - 12), new PointF(x - 7, y - 6), new PointF(x, y - 16), new PointF(x + 7, y - 6), new PointF(x + 16, y - 12), new PointF(x + 12, y) });
        using (var pen = new Pen(Color.FromArgb(135, 76, 38), 1.15f))
        {
          g.FillPath(Brushes.Gold, path);
          g.DrawPath(pen, path);
        }
      }

      g.FillEllipse(Brushes.MediumPurple, x - 3, y - 9, 6, 6);
    }
    else
    {
      using (var fill = new SolidBrush(Color.FromArgb(149, 230, 250)))
      using (var line = new Pen(Color.FromArgb(58, 87, 162), 1))
      {
        for (int k = 0; k < 3; k++)
        {
          float xx = x - 30 + 8 * k, yy = y + 13 - 5 * k;
          var p = new[]
          {
            new PointF(xx, yy - 7),
            new PointF(xx + 4, yy),
            new PointF(xx, yy + 7),
            new PointF(xx - 4, yy)
          };
          g.FillPolygon(fill, p);
          g.DrawPolygon(line, p);
        }
      }
    }
  }
}
